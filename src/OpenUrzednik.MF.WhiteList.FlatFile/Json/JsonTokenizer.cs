using System.Text.Json;

using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Json;

/// <summary>
/// Reads the JSON tokens of a buffer that the caller refills between calls, with the checks of <see cref="Utf8JsonReader"/> at its
/// defaults (#483): one value at the root, no comments, no trailing commas, at most 64 nested containers, strings with no control
/// character and only valid escapes, numbers and literals as RFC 8259 writes them. Like the reader, it checks the input as far as the
/// data goes, so a pass that ends inside a token fails exactly when the reader's would, and it neither validates UTF-8 nor unescapes.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Read"/> reads one token, or stops where the data ends with the unread rest starting at its position (the whitespace and a
/// comma before the rest are consumed: they belong to no token). <see cref="TryReadHash"/> is the fast path of the day file's two lists,
/// almost all of its bytes: a string of 128 hex digits decoded straight from the buffer, with no token in between. The decoder takes a
/// list's hashes only through it.
/// </para>
/// <para>
/// The JSON is untrusted input from the network: each call either consumes data or returns, and nothing throws.
/// </para>
/// </remarks>
internal sealed class JsonTokenizer
{
    /// <summary>The most containers open at once, the default of <see cref="JsonReaderOptions.MaxDepth"/>.</summary>
    internal const int MaxDepth = 64;

    // A hash in a list: its 128 hex digits and its quotes.
    private const int HashTokenLength = WhiteListFlatFileHash.HexLength + 2;

    private const string UnexpectedCharacter = "The flat file's JSON has an unexpected character";
    private const string CutShort = "The flat file's JSON is cut short";
    private const string ControlCharacter = "The flat file's JSON has a control character in the string";
    private const string InvalidEscape = "The flat file's JSON has an invalid escape in the string";
    private const string InvalidLiteral = "The flat file's JSON has an invalid literal";
    private const string InvalidNumber = "The flat file's JSON has an invalid number";
    private const string TooDeep = "The flat file's JSON nests more than 64 containers";

    // Bit d is set when the container at depth d + 1 is an object, clear when it is an array.
    private ulong _objects;
    private int _depth;
    private Expect _expect;

    private enum Expect
    {
        // Before the root value.
        Root,

        // A value: after a property name, or after a comma in an array.
        Value,

        // After '[': a value or the array's end.
        ValueOrEnd,

        // After a comma in an object: a property name.
        Name,

        // After '{': a property name or the object's end.
        NameOrEnd,

        // After a value in a container: a comma or the container's end.
        AfterValue,

        // After the root value: only whitespace.
        Done,
    }

    /// <summary>The token <see cref="Read"/> read last.</summary>
    internal JsonTokenType TokenType { get; private set; }

    /// <summary>
    /// The depth of the last start or end of a container, as <see cref="Utf8JsonReader.CurrentDepth"/> gives it (0 for the root
    /// object's); not set by other tokens.
    /// </summary>
    internal int TokenDepth { get; private set; }

    /// <summary>Where the raw text of the last string or property name (between its quotes), or of the last number, starts in the data.</summary>
    internal int ValueStart { get; private set; }

    /// <summary>The length of that raw text.</summary>
    internal int ValueLength { get; private set; }

    /// <summary>Why the JSON is invalid, once <see cref="Read"/> has returned <see cref="JsonRead.Invalid"/>: a sentence without its period.</summary>
    internal string? Problem { get; private set; }

    /// <summary>
    /// Reads the next token from <paramref name="data"/>, starting at <paramref name="position"/>.
    /// </summary>
    /// <param name="data">The data read so far that earlier calls didn't consume.</param>
    /// <param name="position">Where to read; after the call, where the unread data starts (where the token started, when invalid).</param>
    /// <param name="final">Whether the stream ends with the data: then a token cut short is invalid.</param>
    /// <returns>
    /// <see cref="JsonRead.Token"/>; <see cref="JsonRead.None"/> when the data ends before the next token does (or, when final, after
    /// the root value); <see cref="JsonRead.Invalid"/>, with the <see cref="Problem"/>.
    /// </returns>
    internal JsonRead Read(ReadOnlySpan<byte> data, ref int position, bool final)
    {
        var at = SkipSeparator(data, position);
        position = at;
        if (at == data.Length)
            return !final || _expect == Expect.Done ? JsonRead.None : Fail(CutShort);

        var next = data[at];
        if (next is (byte)'}' or (byte)']')
            return Close(next, ref position);
        if (_expect is Expect.AfterValue or Expect.Done)
            return Fail(UnexpectedCharacter);
        if (_expect is Expect.Name or Expect.NameOrEnd)
            return next == (byte)'"' ? ReadName(data, ref position, final) : Fail(UnexpectedCharacter);
        return ReadValue(data, ref position, final);
    }

    /// <summary>
    /// Reads the next value of an array when it is a string of exactly 128 hex digits, whole in <paramref name="data"/>, and decodes it
    /// into <paramref name="hash"/>, consuming the whitespace and the comma before it.
    /// </summary>
    /// <param name="data">The data read so far that earlier calls didn't consume.</param>
    /// <param name="position">Where to read; after the call, where the unread data starts.</param>
    /// <param name="hash">The hash's 64 bytes; when the call returns false, their content is unspecified.</param>
    /// <returns>False for anything else (the array's end, another value, data that ends first): <see cref="Read"/> then reads it.</returns>
    /// <remarks>Only for the values of an array, which the caller knows it is reading.</remarks>
    internal bool TryReadHash(ReadOnlySpan<byte> data, ref int position, Span<byte> hash)
    {
        var at = SkipWhitespace(data, position);
        if (_expect == Expect.AfterValue)
        {
            if (at == data.Length || data[at] != (byte)',')
                return false;

            // The comma is consumed whatever follows it: Read reads a value that isn't a hash.
            _expect = Expect.Value;
            position = at + 1;
            at = SkipWhitespace(data, position);
        }

        var close = at + HashTokenLength - 1;
        if (close >= data.Length || data[at] != (byte)'"' || data[close] != (byte)'"')
            return false;
        if (!HexDigits.TryDecode(data.Slice(at + 1, WhiteListFlatFileHash.HexLength), hash))
            return false;

        position = close + 1;
        _expect = Expect.AfterValue;
        return true;
    }

    /// <summary>
    /// Whether the last property name is <paramref name="expected"/>, compared as its unescaped text, as
    /// <see cref="Utf8JsonReader.ValueTextEquals(ReadOnlySpan{byte})"/> compares it.
    /// </summary>
    /// <param name="data">The data of the last <see cref="Read"/>.</param>
    /// <param name="expected">A name of ASCII letters.</param>
    /// <remarks>
    /// Only a \u escape below 0x80 can spell an ASCII letter, so any other escape (a simple one such as \n, a code unit outside ASCII,
    /// a lone surrogate) never matches. <see cref="Utf8JsonReader.ValueTextEquals(ReadOnlySpan{byte})"/> throws
    /// <see cref="InvalidOperationException"/> on some names with a lone surrogate; here they are just other names. A name without
    /// escapes takes the same loop: the decoder compares a few names per file, and one path leaves no mutant that only changes the speed
    /// (ADR-0028).
    /// </remarks>
    internal bool NameEquals(ReadOnlySpan<byte> data, ReadOnlySpan<byte> expected)
    {
        var name = data.Slice(ValueStart, ValueLength);
        var matched = 0;
        var i = 0;
        while (i < name.Length)
        {
            int value = name[i];
            var length = 1;
            if (value == '\\')
            {
                // Read has checked the escape: a \u is followed by four hex digits; any other escape spells no letter.
                if (name[i + 1] != (byte)'u')
                    return false;

                value = EscapedCodeUnit(name, i + 2);
                length = 6;
            }

            if (matched == expected.Length || value != expected[matched])
                return false;

            matched++;
            i += length;
        }

        return matched == expected.Length;
    }

    // The code unit of the four hex digits at name[start..], which Read has checked.
    private static int EscapedCodeUnit(ReadOnlySpan<byte> name, int start)
        => (HexValue(name[start]) << 12) | (HexValue(name[start + 1]) << 8) | (HexValue(name[start + 2]) << 4) | HexValue(name[start + 3]);

    // A hex digit's value; -1 for any other byte.
    private static int HexValue(byte value)
    {
        if ((uint)(value - '0') <= 9)
            return value - '0';

        var letter = (value | 0x20) - 'a';
        return (uint)letter <= 5 ? letter + 10 : -1;
    }

    private static bool IsDigit(byte value) => (uint)(value - '0') <= 9;

    private static bool IsWhitespace(byte value) => value is (byte)' ' or (byte)'\n' or (byte)'\r' or (byte)'\t';

    // What may end a number: Utf8JsonReader's delimiters, '/' (a comment's start, which the next token rejects) among them.
    private static bool IsNumberEnd(byte value) => IsWhitespace(value) || value is (byte)',' or (byte)'}' or (byte)']' or (byte)'/';

    private static int SkipWhitespace(ReadOnlySpan<byte> data, int position)
    {
        while (position < data.Length && IsWhitespace(data[position]))
            position++;
        return position;
    }

    private static int SkipDigits(ReadOnlySpan<byte> data, int position)
    {
        while (position < data.Length && IsDigit(data[position]))
            position++;
        return position;
    }

    private bool InObject() => (_objects & (1UL << (_depth - 1))) != 0;

    // The whitespace before the next token, with the comma after a value in a container: where the token starts.
    private int SkipSeparator(ReadOnlySpan<byte> data, int position)
    {
        var at = SkipWhitespace(data, position);
        if (_expect != Expect.AfterValue || at == data.Length || data[at] != (byte)',')
            return at;

        _expect = InObject() ? Expect.Name : Expect.Value;
        return SkipWhitespace(data, at + 1);
    }

    // A container's end: allowed after its start or after a value in it, and only for its own kind.
    private JsonRead Close(byte next, ref int position)
    {
        if (_expect is not (Expect.AfterValue or Expect.NameOrEnd or Expect.ValueOrEnd))
            return Fail(UnexpectedCharacter);

        var isObject = InObject();
        if ((next == (byte)'}') != isObject)
            return Fail(UnexpectedCharacter);

        _depth--;
        TokenDepth = _depth;
        position++;
        return EndValue(isObject ? JsonTokenType.EndObject : JsonTokenType.EndArray);
    }

    private JsonRead Open(bool isObject, ref int position)
    {
        if (_depth == MaxDepth)
            return Fail(TooDeep);

        var bit = 1UL << _depth;
        _objects = isObject ? _objects | bit : _objects & ~bit;
        TokenDepth = _depth;
        _depth++;
        position++;
        _expect = isObject ? Expect.NameOrEnd : Expect.ValueOrEnd;
        TokenType = isObject ? JsonTokenType.StartObject : JsonTokenType.StartArray;
        return JsonRead.Token;
    }

    // A whole value was read (a scalar or a container's end): a comma or the container's end comes next, or nothing after the root.
    private JsonRead EndValue(JsonTokenType type)
    {
        _expect = _depth == 0 ? Expect.Done : Expect.AfterValue;
        TokenType = type;
        return JsonRead.Token;
    }

    private JsonRead ReadValue(ReadOnlySpan<byte> data, ref int position, bool final)
    {
        switch (data[position])
        {
            case (byte)'{':
                return Open(isObject: true, ref position);
            case (byte)'[':
                return Open(isObject: false, ref position);
            case (byte)'"':
                return ReadString(data, ref position, final);
            case (byte)'t':
                return ReadLiteral(data, ref position, final, "true"u8, JsonTokenType.True);
            case (byte)'f':
                return ReadLiteral(data, ref position, final, "false"u8, JsonTokenType.False);
            case (byte)'n':
                return ReadLiteral(data, ref position, final, "null"u8, JsonTokenType.Null);
            default:
                return ReadNumber(data, ref position, final);
        }
    }

    private JsonRead ReadString(ReadOnlySpan<byte> data, ref int position, bool final)
    {
        var read = ScanString(data, position, final, out var end);
        if (read != JsonRead.Token)
            return read;

        position = end;
        return EndValue(JsonTokenType.String);
    }

    // A property name with the colon after it: like Utf8JsonReader's, the token is whole only with its colon.
    private JsonRead ReadName(ReadOnlySpan<byte> data, ref int position, bool final)
    {
        var read = ScanString(data, position, final, out var end);
        if (read != JsonRead.Token)
            return read;

        var colon = SkipWhitespace(data, end);
        if (colon == data.Length)
            return Incomplete(final);
        if (data[colon] != (byte)':')
            return Fail(UnexpectedCharacter);

        position = colon + 1;
        _expect = Expect.Value;
        TokenType = JsonTokenType.PropertyName;
        return JsonRead.Token;
    }

    // The string whose opening quote is at data[start]: on a token, end is the position after its closing quote and its raw text is in
    // ValueStart and ValueLength.
    private JsonRead ScanString(ReadOnlySpan<byte> data, int start, bool final, out int end)
    {
        end = start;
        var i = start + 1;
        while (i < data.Length)
        {
            var value = data[i];
            if (value == (byte)'"')
            {
                ValueStart = start + 1;
                ValueLength = i - ValueStart;
                end = i + 1;
                return JsonRead.Token;
            }

            if (value < 0x20)
                return Fail(ControlCharacter);

            var length = 1;
            if (value == (byte)'\\')
            {
                length = EscapeLength(data, i);
                if (length <= 0)
                    return length == 0 ? Incomplete(final) : Fail(InvalidEscape);
            }

            i += length;
        }

        return Incomplete(final);
    }

    // The escape whose backslash is at data[at]: its length (2, or 6 for \uXXXX), 0 when the data ends inside it, -1 when it is invalid.
    private static int EscapeLength(ReadOnlySpan<byte> data, int at)
    {
        if (at + 1 == data.Length)
            return 0;

        var kind = data[at + 1];
        if (kind != (byte)'u')
            return "\"\\/bfnrt"u8.IndexOf(kind) >= 0 ? 2 : -1;

        for (var i = at + 2; i < at + 6; i++)
        {
            if (i == data.Length)
                return 0;
            if (HexValue(data[i]) < 0)
                return -1;
        }

        return 6;
    }

    private JsonRead ReadLiteral(ReadOnlySpan<byte> data, ref int position, bool final, ReadOnlySpan<byte> literal, JsonTokenType type)
    {
        var available = Math.Min(literal.Length, data.Length - position);
        if (!data.Slice(position, available).SequenceEqual(literal.Slice(0, available)))
            return Fail(InvalidLiteral);
        if (available < literal.Length)
            return Incomplete(final);

        position += literal.Length;
        return EndValue(type);
    }

    // -?(0|[1-9][0-9]*)(\.[0-9]+)?([eE][+-]?[0-9]+)?, ended by whitespace, a comma, a container's end or '/'.
    private JsonRead ReadNumber(ReadOnlySpan<byte> data, ref int position, bool final)
    {
        var i = position;
        if (data[i] == (byte)'-')
            i++;
        else if (!IsDigit(data[i]))
            return Fail(UnexpectedCharacter);

        var read = ReadNumberParts(data, ref i, final);
        if (read != JsonRead.Token)
            return read;
        // At the data's end a number is whole only at the root of a final pass: in a container, Utf8JsonReader rejects it without
        // returning it.
        if (i == data.Length)
            return final && _depth == 0 ? EndNumber(ref position, i) : Incomplete(final);
        return IsNumberEnd(data[i]) ? EndNumber(ref position, i) : Fail(InvalidNumber);
    }

    // The integer part from data[i] (0, or digits that don't start with 0: a digit after the 0 fails as the number's end), the fraction
    // and the exponent; i moves past them.
    private JsonRead ReadNumberParts(ReadOnlySpan<byte> data, ref int i, bool final)
    {
        var read = JsonRead.Token;
        if (i < data.Length && data[i] == (byte)'0')
            i++;
        else
            read = RequireDigits(data, ref i, final);

        if (read != JsonRead.Token)
            return read;
        if (i < data.Length && data[i] == (byte)'.')
        {
            i++;
            read = RequireDigits(data, ref i, final);
            if (read != JsonRead.Token)
                return read;
        }

        if (i == data.Length || (data[i] | 0x20) != (byte)'e')
            return JsonRead.Token;

        i++;
        if (i < data.Length && data[i] is (byte)'+' or (byte)'-')
            i++;
        return RequireDigits(data, ref i, final);
    }

    // At least one digit at data[i], after a sign, a decimal point or an exponent's mark; i moves past the digits.
    private JsonRead RequireDigits(ReadOnlySpan<byte> data, ref int i, bool final)
    {
        if (i == data.Length)
            return Incomplete(final);
        if (!IsDigit(data[i]))
            return Fail(InvalidNumber);

        i = SkipDigits(data, i + 1);
        return JsonRead.Token;
    }

    private JsonRead EndNumber(ref int position, int end)
    {
        ValueStart = position;
        ValueLength = end - position;
        position = end;
        return EndValue(JsonTokenType.Number);
    }

    private JsonRead Incomplete(bool final) => final ? Fail(CutShort) : JsonRead.None;

    private JsonRead Fail(string problem)
    {
        Problem = problem;
        return JsonRead.Invalid;
    }
}

/// <summary>What <see cref="JsonTokenizer.Read"/> found.</summary>
internal enum JsonRead
{
    /// <summary>A token.</summary>
    Token,

    /// <summary>No token: the data ends before the next one does, or the JSON has ended.</summary>
    None,

    /// <summary>Invalid JSON.</summary>
    Invalid,
}

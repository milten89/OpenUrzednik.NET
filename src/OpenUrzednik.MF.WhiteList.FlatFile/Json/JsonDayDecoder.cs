using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Json;

/// <summary>
/// Decodes the ministry's JSON into a binary day file in one pass (ADR-0027), reading it with a <see cref="JsonTokenizer"/> over a
/// bounded buffer: <c>naglowek</c> (<c>dataGenerowaniaDanych</c> <c>"yyyymmdd"</c>, <c>liczbaTransformacji</c> as a string or a
/// number), <c>skrotyPodatnikowCzynnych</c>, <c>skrotyPodatnikowZwolnionych</c> (128 hex digits each, strictly ascending) and
/// <c>maski</c>, in any order; other properties are skipped.
/// </summary>
/// <remarks>
/// <para>
/// Each read of the stream is followed by one pass of the tokenizer over the buffer and one write of the hashes it decoded, so the loop
/// ends with the stream. The lists' hashes, almost all of the file, come through the tokenizer's fast path
/// (<see cref="JsonTokenizer.TryReadHash"/>, #483), decoded straight from the buffer; any other value in a list is an error. Values are
/// checked on their raw text: the ministry never escapes a digit or a letter, and an escaped value's raw text holds a backslash, which
/// no check accepts, so it is rejected without unescaping.
/// </para>
/// <para>
/// JSON that can't be read or breaks the format or a limit is a <see cref="SerializationError"/> (with a <see cref="JsonException"/>
/// when the JSON itself is invalid); a list out of order is a <see cref="WhiteListFlatFileNotSortedError"/> and another day a
/// <see cref="WhiteListFlatFileDateMismatchError"/>. On a failure the output file is deleted. I/O failures of the work directory
/// propagate (ADR-0027).
/// </para>
/// </remarks>
internal sealed class JsonDayDecoder
{
    internal const int DefaultBufferLength = 256 * 1024;

    private readonly DateOnly _expectedDate;
    private readonly long _maxListCount;
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP006:Implement IDisposable", Justification = "Borrowed: DecodeAsync creates the writer in a using that outlives the decoder.")]
    private readonly BinaryDayWriter _writer;
    private readonly byte[] _buffer;
    // The hashes of one pass: as long as the read buffer, since each 64-byte hash takes at least 130 bytes of JSON.
    private readonly byte[] _stage;
    private readonly JsonTokenizer _tokenizer = new();

    // The lists that started in the current buffer, each with the position in the stage of its first hash.
    private readonly List<(Property List, int Start)> _starts = [];
    private readonly List<string> _masks = [];
    private Context _context = Context.Start;
    private Context _skipReturn;
    private int _skipDepth;
    private Property _property;
    private int _staged;
    private long _listCount;
    private SortedHashScanner? _scanner;
    private WhiteListFlatFileList _list;
    private bool _seenHeader;
    private bool _seenActive;
    private bool _seenExempt;
    private bool _seenMasks;
    private bool _seenDate;
    private bool _seenTransformationCount;
    private DateOnly _date;
    private int _transformationCount;
    // Where the buffer's first byte is in the stream, for the position in an error.
    private long _offset;
    private OpenUrzednikError? _error;

    private JsonDayDecoder(DateOnly expectedDate, long maxListCount, BinaryDayWriter writer, int bufferLength)
    {
        _expectedDate = expectedDate;
        _maxListCount = maxListCount;
        _writer = writer;
        _buffer = new byte[bufferLength];
        _stage = new byte[bufferLength];
    }

    private enum Context
    {
        Start,
        Root,
        RootValue,
        Header,
        HeaderValue,
        List,
        Masks,
        Skip,
    }

    private enum Property
    {
        Other,
        Header,
        Active,
        Exempt,
        Masks,
        Date,
        TransformationCount,
    }

    /// <summary>
    /// Decodes <paramref name="json"/> into a new binary day file at <paramref name="outputPath"/>.
    /// </summary>
    /// <param name="json">The JSON, read to its end.</param>
    /// <param name="outputPath">A file that doesn't exist yet, in the work directory.</param>
    /// <param name="expectedDate">The day the caller asked for.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    internal static Task<OpenUrzednikResult<BinaryDayInfo>> DecodeAsync(Stream json, string outputPath, DateOnly expectedDate, CancellationToken cancellationToken)
        => DecodeAsync(json, outputPath, expectedDate, new DecoderSettings(), cancellationToken);

    /// <summary>
    /// Decodes <paramref name="json"/> into a new binary day file at <paramref name="outputPath"/>, with the given settings.
    /// </summary>
    /// <param name="json">The JSON, read to its end.</param>
    /// <param name="outputPath">A file that doesn't exist yet, in the work directory.</param>
    /// <param name="expectedDate">The day the caller asked for.</param>
    /// <param name="settings">The buffer and the limits (tests use small ones).</param>
    /// <param name="cancellationToken">The caller's token.</param>
    internal static async Task<OpenUrzednikResult<BinaryDayInfo>> DecodeAsync(Stream json, string outputPath, DateOnly expectedDate,
        DecoderSettings settings, CancellationToken cancellationToken)
    {
        using var writer = new BinaryDayWriter(outputPath, settings.WrapFile);
        var decoder = new JsonDayDecoder(expectedDate, settings.MaxListCount, writer, settings.BufferLength);
        return await decoder.RunAsync(json, settings.MaxLength, cancellationToken).ConfigureAwait(false);
    }

    private static OpenUrzednikResult<BinaryDayInfo> Fail(OpenUrzednikError error) => new(error);

    private async Task<OpenUrzednikResult<BinaryDayInfo>> RunAsync(Stream json, long maxLength, CancellationToken cancellationToken)
    {
        var buffer = _buffer;
        var start = 0;
        var end = 0;
        long total = 0;
        var final = false;
        while (!final)
        {
            // What the last pass couldn't read yet (an incomplete token) moves to the start, and the stream fills the rest.
            buffer.AsSpan(start, end - start).CopyTo(buffer);
            end -= start;
            if (end == buffer.Length)
                return Fail(new SerializationError("The flat file's JSON has a value longer than the decoder's buffer."));

            var read = await json.ReadAsync(buffer.AsMemory(end, buffer.Length - end), cancellationToken).ConfigureAwait(false);
            final = read == 0;
            end += read;
            total += read;
            if (total > maxLength)
                return Fail(new SerializationError("The flat file's JSON is longer than the limit."));

            // A failed pass leaves its error in _error, as does a list out of order.
            _offset = total - end;
            if (!Process(end, final, out start) || !await FlushAsync(cancellationToken).ConfigureAwait(false))
                return Fail(_error!);
        }

        if (!_seenHeader || !_seenActive || !_seenExempt || !_seenMasks)
            return Fail(new SerializationError("The flat file's JSON lacks its header, a list of hashes or the masks."));

        var info = await _writer.CompleteAsync(_date, _transformationCount, _masks, cancellationToken).ConfigureAwait(false);
        return new OpenUrzednikResult<BinaryDayInfo>(info);
    }

    // Writes the hashes the last pass decoded, each to its list, beginning a list in the writer where it started in the stage.
    private async ValueTask<bool> FlushAsync(CancellationToken cancellationToken)
    {
        var from = 0;
        foreach (var (list, at) in _starts)
        {
            if (!await WriteStagedAsync(from, at, cancellationToken).ConfigureAwait(false))
                return false;

            if (list == Property.Active)
                Begin(_writer.Active, WhiteListFlatFileList.Active);
            else
                Begin(_writer.Exempt, WhiteListFlatFileList.Exempt);
            from = at;
        }

        _starts.Clear();
        var written = await WriteStagedAsync(from, _staged, cancellationToken).ConfigureAwait(false);
        _staged = 0;
        return written;
    }

    private void Begin(SortedHashScanner scanner, WhiteListFlatFileList list)
    {
        if (list == WhiteListFlatFileList.Active)
            _writer.BeginActive();
        else
            _writer.BeginExempt();
        _scanner = scanner;
        _list = list;
    }

    // Writes the staged hashes [from, to) to the list begun last, and checks its order.
    private async ValueTask<bool> WriteStagedAsync(int from, int to, CancellationToken cancellationToken)
    {
        if (from == to)
            return true;

        var length = (to - from) * WhiteListFlatFileHash.Size;
        await _writer.WriteAsync(_stage, from * WhiteListFlatFileHash.Size, length, cancellationToken).ConfigureAwait(false);
        var scanner = _scanner!;
        if (scanner.IsSorted)
            return true;

        _error = BinaryDayValidator.NotSorted(_list, scanner);
        return false;
    }

    // Reads every token that is whole in the buffer's first `length` bytes; false when one fails, with its error in _error.
    private bool Process(int length, bool final, out int consumed)
    {
        var data = new ReadOnlySpan<byte>(_buffer, 0, length);
        consumed = 0;
        var processed = true;
        while (processed)
        {
            if (_context == Context.List)
                StageHashes(data, ref consumed);

            var read = _tokenizer.Read(data, ref consumed, final);
            if (read == JsonRead.None)
                break;

            processed = read == JsonRead.Token ? Handle(data) : Unreadable(consumed);
        }

        return processed;
    }

    // Decodes the list's hashes that are whole in the data straight into the stage; stops at anything else (the list's end, another
    // value, the data's end, the limit), which the tokenizer then reads as a token.
    private void StageHashes(ReadOnlySpan<byte> data, ref int position)
    {
        while (_listCount != _maxListCount
            && _tokenizer.TryReadHash(data, ref position, _stage.AsSpan(_staged * WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size)))
        {
            _staged++;
            _listCount++;
        }
    }

    private bool Handle(ReadOnlySpan<byte> data)
    {
        switch (_context)
        {
            case Context.Start:
                if (_tokenizer.TokenType != JsonTokenType.StartObject)
                    return Invalid("The flat file's JSON isn't an object.");
                _context = Context.Root;
                return true;
            case Context.Root:
                // The root object's end needs nothing; the tokenizer rejects anything after it.
                if (_tokenizer.TokenType == JsonTokenType.EndObject)
                    return true;

                _property = RootProperty(data);
                _context = Context.RootValue;
                return true;
            case Context.RootValue:
                return StartRootValue();
            case Context.Header:
                return HandleHeader(data);
            case Context.HeaderValue:
                return HandleHeaderValue(data);
            case Context.List:
                return HandleListValue();
            case Context.Masks:
                return HandleMask(data);
            default:
                // Context.Skip: the value of a property the decoder doesn't use ends at the depth it started at.
                if (_tokenizer.TokenDepth == _skipDepth && _tokenizer.TokenType is JsonTokenType.EndObject or JsonTokenType.EndArray)
                    _context = _skipReturn;
                return true;
        }
    }

    private Property RootProperty(ReadOnlySpan<byte> data)
    {
        if (_tokenizer.NameEquals(data, "naglowek"u8))
            return Property.Header;
        if (_tokenizer.NameEquals(data, "skrotyPodatnikowCzynnych"u8))
            return Property.Active;
        if (_tokenizer.NameEquals(data, "skrotyPodatnikowZwolnionych"u8))
            return Property.Exempt;
        if (_tokenizer.NameEquals(data, "maski"u8))
            return Property.Masks;
        return Property.Other;
    }

    private bool StartRootValue()
    {
        var type = _tokenizer.TokenType;
        switch (_property)
        {
            case Property.Header:
                if (!First(ref _seenHeader) || type != JsonTokenType.StartObject)
                    return Invalid("The flat file's JSON has no single header object.");
                _context = Context.Header;
                return true;
            case Property.Active:
                if (!First(ref _seenActive) || type != JsonTokenType.StartArray)
                    return Invalid("The flat file's JSON has no single array of active taxpayers.");
                return StartList(Property.Active);
            case Property.Exempt:
                if (!First(ref _seenExempt) || type != JsonTokenType.StartArray)
                    return Invalid("The flat file's JSON has no single array of exempt taxpayers.");
                return StartList(Property.Exempt);
            case Property.Masks:
                if (!First(ref _seenMasks) || type != JsonTokenType.StartArray)
                    return Invalid("The flat file's JSON has no single array of masks.");
                _context = Context.Masks;
                return true;
            default:
                return Skip(Context.Root);
        }
    }

    private bool StartList(Property list)
    {
        _starts.Add((list, _staged));
        _listCount = 0;
        _context = Context.List;
        return true;
    }

    private bool HandleHeader(ReadOnlySpan<byte> data)
    {
        if (_tokenizer.TokenType == JsonTokenType.EndObject)
        {
            if (!_seenDate || !_seenTransformationCount)
                return Invalid("The flat file's JSON header lacks the date or the number of rounds.");
            _context = Context.Root;
            return true;
        }

        _property = _tokenizer.NameEquals(data, "dataGenerowaniaDanych"u8) ? Property.Date
            : _tokenizer.NameEquals(data, "liczbaTransformacji"u8) ? Property.TransformationCount
            : Property.Other;
        _context = Context.HeaderValue;
        return true;
    }

    private bool HandleHeaderValue(ReadOnlySpan<byte> data)
    {
        switch (_property)
        {
            case Property.Date:
                return ReadDate(data);
            case Property.TransformationCount:
                if (!First(ref _seenTransformationCount) || !TryGetCount(data, out _transformationCount)
                    || _transformationCount < FlatFileLimits.MinTransformationCount || _transformationCount > FlatFileLimits.MaxTransformationCount)
                {
                    return Invalid("The flat file's JSON header has no single valid number of rounds.");
                }

                _context = Context.Header;
                return true;
            default:
                return Skip(Context.Header);
        }
    }

    private bool ReadDate(ReadOnlySpan<byte> data)
    {
        // The number is declared before the condition, so mutation testing can change the condition (ADR-0028, /stryker section 5).
        var number = 0;
        var digits = First(ref _seenDate) && TryGetDigits(data, out number);
        if (!digits || !DayDate.TryFromNumber(number, out _date))
            return Invalid("The flat file's JSON header has no single valid date.");
        if (_date.DayNumber != _expectedDate.DayNumber)
        {
            _error = new WhiteListFlatFileDateMismatchError("The flat file holds another day than the one requested.",
                _expectedDate.ToPublicDate(), _date.ToPublicDate());
            return false;
        }

        _context = Context.Header;
        return true;
    }

    // A value in a list that the fast path (StageHashes) didn't take: it takes every hash of 128 hex digits below the limit, so anything
    // but the list's end is an error.
    private bool HandleListValue()
    {
        if (_tokenizer.TokenType == JsonTokenType.EndArray)
        {
            _context = Context.Root;
            return true;
        }

        if (_listCount == _maxListCount)
            return Invalid("A list of the flat file's JSON is longer than the limit.");
        return Invalid("A list of the flat file's JSON holds a value that isn't a hash of 128 hex digits.");
    }

    private bool HandleMask(ReadOnlySpan<byte> data)
    {
        if (_tokenizer.TokenType == JsonTokenType.EndArray)
        {
            _context = Context.Root;
            return true;
        }

        if (_masks.Count == FlatFileLimits.MaxMaskCount)
            return Invalid("The flat file's JSON has more masks than the limit.");
        if (_tokenizer.TokenType != JsonTokenType.String || !DayMasks.IsValid(Value(data)))
            return Invalid("The flat file's JSON holds a mask that isn't 26 digits, X or Y.");

        // The mask is ASCII: IsValid accepts only digits, X and Y.
        _masks.Add(Encoding.ASCII.GetString(_buffer, _tokenizer.ValueStart, _tokenizer.ValueLength));
        return true;
    }

    private bool Skip(Context returnTo)
    {
        if (_tokenizer.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
        {
            _skipDepth = _tokenizer.TokenDepth;
            _skipReturn = returnTo;
            _context = Context.Skip;
            return true;
        }

        _context = returnTo;
        return true;
    }

    // The raw text of the last string or number.
    private ReadOnlySpan<byte> Value(ReadOnlySpan<byte> data) => data.Slice(_tokenizer.ValueStart, _tokenizer.ValueLength);

    // A date written as "yyyymmdd".
    private bool TryGetDigits(ReadOnlySpan<byte> data, out int value)
    {
        value = 0;
        return _tokenizer.TokenType == JsonTokenType.String && _tokenizer.ValueLength == DayDate.Length && DayDate.TryParseDigits(Value(data), out value);
    }

    // The number of rounds: "5000" in the files so far, or a plain number. A number that isn't 1 to 9 digits (a sign, a fraction, an
    // exponent, 10 digits or more) is out of the range anyway, as Utf8JsonReader.TryGetInt32 and the range check made it before #483.
    private bool TryGetCount(ReadOnlySpan<byte> data, out int value)
    {
        value = 0;
        return _tokenizer.TokenType is JsonTokenType.Number or JsonTokenType.String && DayDate.TryParseDigits(Value(data), out value);
    }

    // True the first time a property is seen; false for a duplicate.
    private static bool First(ref bool seen)
    {
        var first = !seen;
        seen = true;
        return first;
    }

    private bool Invalid(string message)
    {
        _error = new SerializationError(message);
        return false;
    }

    // The tokenizer found invalid JSON in the token starting at `position`: the exception says what and where.
    private bool Unreadable(int position)
    {
        var detail = _tokenizer.Problem + " at byte " + (_offset + position).ToString(CultureInfo.InvariantCulture) + ".";
        _error = new SerializationError("The flat file's JSON can't be read.", new JsonException(detail));
        return false;
    }
}

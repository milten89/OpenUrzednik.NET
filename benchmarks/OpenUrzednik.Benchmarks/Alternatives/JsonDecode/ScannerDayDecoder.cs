using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Alternatives.JsonDecode;

/// <summary>
/// A prototype of the JSON decoder for the ministry's fixed format (#464, step 5): a hand-written scanner over a refilled buffer. The
/// two lists, almost all of the file, are read as <c>"</c> + 128 hex digits + <c>"</c> items separated by commas and whitespace, without
/// a tokenizer; the header, the masks and any other property are cut out whole and read with <see cref="Utf8JsonReader"/>. It writes
/// through the package's <see cref="BinaryDayWriter"/>, so the output is the same binary day file.
/// </summary>
/// <remarks>
/// A prototype: it checks what the package's decoder checks on the ministry's files (the header's date and rounds, 128 hex digits per
/// hash, the order and the limits of each list, the masks, a single occurrence of each section), and rejects any other shape of a list
/// (an escaped or non-string item), but it isn't a full JSON validator outside the lists: a property name with an escape is an error,
/// and a value it skips is only checked for balanced brackets and strings.
/// </remarks>
internal sealed class ScannerDayDecoder
{
    private const int ItemLength = 130;

    private readonly Stream _json;
    private readonly byte[] _buffer;
    private readonly byte[] _stage;
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP006:Implement IDisposable", Justification = "Borrowed: DecodeAsync creates the writer in a using that outlives the decoder.")]
    private readonly BinaryDayWriter _writer;
    private readonly HexDecoderKind _hex;
    private readonly DateOnly _expectedDate;
    private readonly List<string> _masks = [];
    private int _position;
    private int _end;
    private long _total;
    private OpenUrzednikError? _error;
    private DateOnly _date;
    private int _transformationCount;

    private ScannerDayDecoder(Stream json, BinaryDayWriter writer, int bufferLength, HexDecoderKind hex, DateOnly expectedDate)
    {
        _json = json;
        _writer = writer;
        _buffer = new byte[bufferLength];
        // A pass decodes at most one buffer's items, each at least 130 bytes of JSON for 64 bytes of hash.
        _stage = new byte[bufferLength];
        _hex = hex;
        _expectedDate = expectedDate;
    }

    internal static async Task<OpenUrzednikResult<BinaryDayInfo>> DecodeAsync(Stream json, string outputPath, DateOnly expectedDate, int bufferLength,
        HexDecoderKind hex, CancellationToken cancellationToken, Func<Stream, Stream>? wrapFile = null)
    {
        using var writer = new BinaryDayWriter(outputPath, wrapFile ?? (static stream => stream));
        var decoder = new ScannerDayDecoder(json, writer, bufferLength, hex, expectedDate);
        var completed = await decoder.RunAsync(cancellationToken).ConfigureAwait(false);
        if (!completed)
            return new OpenUrzednikResult<BinaryDayInfo>(decoder._error ?? new SerializationError("The flat file's JSON can't be read."));
        var info = await writer.CompleteAsync(decoder._date, decoder._transformationCount, decoder._masks, cancellationToken).ConfigureAwait(false);
        return new OpenUrzednikResult<BinaryDayInfo>(info);
    }

    private static bool IsWhitespace(byte value) => value is (byte)' ' or (byte)'\n' or (byte)'\r' or (byte)'\t';

    private async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        bool seenHeader = false, seenActive = false, seenExempt = false, seenMasks = false;
        if (await PeekAsync(cancellationToken).ConfigureAwait(false) != '{')
            return Invalid("The flat file's JSON isn't an object.");
        _position++;
        var first = true;
        while (true)
        {
            var next = await PeekAsync(cancellationToken).ConfigureAwait(false);
            if (next == '}' && first)
            {
                _position++;
                break;
            }

            if (!first)
            {
                if (next == '}')
                {
                    _position++;
                    break;
                }

                if (next != ',')
                    return Invalid("The flat file's JSON has no comma between two properties.");
                _position++;
            }

            first = false;
            var name = await ReadNameAsync(cancellationToken).ConfigureAwait(false);
            if (name is null)
                return false;

            switch (name)
            {
                case "naglowek":
                    if (!Once(ref seenHeader))
                        return Invalid("The flat file's JSON has two headers.");
                    var header = await CaptureAsync(capture: true, cancellationToken).ConfigureAwait(false);
                    if (header is null || !ReadHeader(header))
                        return false;
                    break;
                case "skrotyPodatnikowCzynnych":
                    if (!Once(ref seenActive))
                        return Invalid("The flat file's JSON has two active lists.");
                    _writer.BeginActive();
                    if (!await ReadListAsync(_writer.Active, WhiteListFlatFileList.Active, cancellationToken).ConfigureAwait(false))
                        return false;
                    break;
                case "skrotyPodatnikowZwolnionych":
                    if (!Once(ref seenExempt))
                        return Invalid("The flat file's JSON has two exempt lists.");
                    _writer.BeginExempt();
                    if (!await ReadListAsync(_writer.Exempt, WhiteListFlatFileList.Exempt, cancellationToken).ConfigureAwait(false))
                        return false;
                    break;
                case "maski":
                    if (!Once(ref seenMasks))
                        return Invalid("The flat file's JSON has two lists of masks.");
                    var masks = await CaptureAsync(capture: true, cancellationToken).ConfigureAwait(false);
                    if (masks is null || !ReadMasks(masks))
                        return false;
                    break;
                default:
                    if (await CaptureAsync(capture: false, cancellationToken).ConfigureAwait(false) is null)
                        return false;
                    break;
            }
        }

        if (await PeekAsync(cancellationToken).ConfigureAwait(false) != -1)
            return Invalid("The flat file's JSON has something after its root object.");
        if (!seenHeader || !seenActive || !seenExempt || !seenMasks)
            return Invalid("The flat file's JSON lacks its header, a list of hashes or the masks.");
        return true;
    }

    // The list's items, decoded straight from the buffer: whitespace, '"' + 128 digits + '"', whitespace, ',' or ']'.
    private async Task<bool> ReadListAsync(SortedHashScanner scanner, WhiteListFlatFileList list, CancellationToken cancellationToken)
    {
        if (await PeekAsync(cancellationToken).ConfigureAwait(false) != '[')
            return Invalid("A list of the flat file's JSON isn't an array.");
        _position++;
        var needSeparator = false;
        var first = true;
        long count = 0;
        while (true)
        {
            var buffer = _buffer;
            var position = _position;
            var end = _end;
            var staged = 0;
            var done = false;
            while (true)
            {
                while (position < end && IsWhitespace(buffer[position]))
                    position++;
                if (position == end)
                    break;
                var next = buffer[position];
                if (needSeparator || first)
                {
                    if (next == ']')
                    {
                        position++;
                        done = true;
                        break;
                    }

                    if (needSeparator)
                    {
                        if (next != ',')
                            return Invalid("A list of the flat file's JSON has no comma between two hashes.");
                        position++;
                        needSeparator = false;
                        continue;
                    }
                }

                first = false;
                if (end - position < ItemLength)
                    break;
                if (next != '"' || buffer[position + ItemLength - 1] != '"')
                    return Invalid("A list of the flat file's JSON holds a value that isn't a hash of 128 hex digits.");
                if (count == FlatFileLimits.MaxListCount)
                    return Invalid("A list of the flat file's JSON is longer than the limit.");
                if (!HexDecoders.Decode(_hex, buffer.AsSpan(position + 1, ItemLength - 2), _stage.AsSpan(staged * WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size)))
                    return Invalid("A list of the flat file's JSON holds a value that isn't a hash of 128 hex digits.");
                staged++;
                count++;
                position += ItemLength;
                needSeparator = true;
            }

            _position = position;
            if (staged != 0)
            {
                await _writer.WriteAsync(_stage, 0, staged * WhiteListFlatFileHash.Size, cancellationToken).ConfigureAwait(false);
                if (!scanner.IsSorted)
                {
                    _error = BinaryDayValidator.NotSorted(list, scanner);
                    return false;
                }
            }

            if (done)
                return true;
            if (!await FillAsync(cancellationToken).ConfigureAwait(false))
                return Invalid("The flat file's JSON ends inside a list.");
        }
    }

    // A property name and its colon; null (with the error) when it isn't a plain string.
    private async Task<string?> ReadNameAsync(CancellationToken cancellationToken)
    {
        if (await PeekAsync(cancellationToken).ConfigureAwait(false) != '"')
        {
            Invalid("The flat file's JSON has a property without a name.");
            return null;
        }

        _position++;
        while (true)
        {
            var close = Array.IndexOf(_buffer, (byte)'"', _position, _end - _position);
            if (close >= 0)
            {
                if (Array.IndexOf(_buffer, (byte)'\\', _position, close - _position) >= 0)
                {
                    Invalid("The flat file's JSON has an escaped property name.");
                    return null;
                }

                var name = Encoding.UTF8.GetString(_buffer, _position, close - _position);
                _position = close + 1;
                if (await PeekAsync(cancellationToken).ConfigureAwait(false) != ':')
                {
                    Invalid("The flat file's JSON has a property name without a colon.");
                    return null;
                }

                _position++;
                return name;
            }

            if (!await FillAsync(cancellationToken).ConfigureAwait(false))
            {
                Invalid("The flat file's JSON ends inside a property name.");
                return null;
            }
        }
    }

    // One whole value (balanced brackets, strings with escapes), copied out when `capture`; null (with the error) when it doesn't end.
    private async Task<byte[]?> CaptureAsync(bool capture, CancellationToken cancellationToken)
    {
        if (await PeekAsync(cancellationToken).ConfigureAwait(false) == -1)
        {
            Invalid("The flat file's JSON ends before a value.");
            return null;
        }

        using var copy = capture ? new MemoryStream() : null;
        var depth = 0;
        var inString = false;
        var escaped = false;
        var started = false;
        while (true)
        {
            var from = _position;
            var position = _position;
            var ended = false;
            for (; position < _end; position++)
            {
                var value = _buffer[position];
                if (inString)
                {
                    if (escaped)
                        escaped = false;
                    else if (value == '\\')
                        escaped = true;
                    else if (value == '"')
                        inString = false;
                    if (!inString && depth == 0)
                    {
                        position++;
                        ended = true;
                        break;
                    }

                    continue;
                }

                if (value is (byte)'{' or (byte)'[')
                {
                    depth++;
                }
                else if (value is (byte)'}' or (byte)']')
                {
                    if (depth == 0)
                    {
                        // A scalar value ends at its container's closing bracket.
                        ended = true;
                        break;
                    }

                    depth--;
                    if (depth == 0)
                    {
                        position++;
                        ended = true;
                        break;
                    }
                }
                else if (value == '"')
                {
                    inString = true;
                }
                else if (depth == 0 && started && (value == ',' || IsWhitespace(value)))
                {
                    ended = true;
                    break;
                }

                started = true;
            }

            copy?.Write(_buffer, from, position - from);
            _position = position;
            if (ended)
                return copy?.ToArray() ?? [];
            if (!await FillAsync(cancellationToken).ConfigureAwait(false))
            {
                if (depth == 0 && !inString && started)
                    return copy?.ToArray() ?? [];
                Invalid("The flat file's JSON ends inside a value.");
                return null;
            }
        }
    }

    private bool ReadHeader(byte[] header)
    {
        try
        {
            var reader = new Utf8JsonReader(header);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return Invalid("The flat file's JSON has no single header object.");
            bool seenDate = false, seenRounds = false;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var isDate = reader.ValueTextEquals("dataGenerowaniaDanych"u8);
                var isRounds = reader.ValueTextEquals("liczbaTransformacji"u8);
                reader.Read();
                if (isDate)
                {
                    if (!Once(ref seenDate) || reader.TokenType != JsonTokenType.String || reader.ValueSpan.Length != 8
                        || !DayDate.TryParseDigits(reader.ValueSpan, out var number) || !DayDate.TryFromNumber(number, out _date))
                    {
                        return Invalid("The flat file's JSON header has no single valid date.");
                    }

                    if (_date.DayNumber != _expectedDate.DayNumber)
                    {
                        _error = new WhiteListFlatFileDateMismatchError("The flat file holds another day than the one requested.",
                            _expectedDate.ToPublicDate(), _date.ToPublicDate());
                        return false;
                    }
                }
                else if (isRounds)
                {
                    var valid = reader.TokenType == JsonTokenType.Number ? reader.TryGetInt32(out _transformationCount)
                        : reader.TokenType == JsonTokenType.String && DayDate.TryParseDigits(reader.ValueSpan, out _transformationCount);
                    if (!Once(ref seenRounds) || !valid || _transformationCount < FlatFileLimits.MinTransformationCount
                        || _transformationCount > FlatFileLimits.MaxTransformationCount)
                    {
                        return Invalid("The flat file's JSON header has no single valid number of rounds.");
                    }
                }
                else
                {
                    reader.Skip();
                }
            }

            return (seenDate && seenRounds) || Invalid("The flat file's JSON header lacks the date or the number of rounds.");
        }
        catch (JsonException exception)
        {
            _error = new SerializationError("The flat file's JSON can't be read.", exception);
            return false;
        }
    }

    private bool ReadMasks(byte[] masks)
    {
        try
        {
            var reader = new Utf8JsonReader(masks);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray)
                return Invalid("The flat file's JSON has no single array of masks.");
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (_masks.Count == FlatFileLimits.MaxMaskCount)
                    return Invalid("The flat file's JSON has more masks than the limit.");
                if (reader.TokenType != JsonTokenType.String || !DayMasks.IsValid(reader.ValueSpan))
                    return Invalid("The flat file's JSON holds a mask that isn't 26 digits, X or Y.");
                _masks.Add(reader.GetString()!);
            }

            return true;
        }
        catch (JsonException exception)
        {
            _error = new SerializationError("The flat file's JSON can't be read.", exception);
            return false;
        }
    }

    // The next byte after whitespace, refilling as needed; -1 at the end of the stream.
    private async ValueTask<int> PeekAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            while (_position < _end && IsWhitespace(_buffer[_position]))
                _position++;
            if (_position < _end)
                return _buffer[_position];
            if (!await FillAsync(cancellationToken).ConfigureAwait(false))
                return -1;
        }
    }

    // Moves the unread bytes to the front and reads more; false at the end of the stream (or with a buffer full of one value).
    private async ValueTask<bool> FillAsync(CancellationToken cancellationToken)
    {
        var unread = _end - _position;
        if (unread == _buffer.Length)
            return false;
        Buffer.BlockCopy(_buffer, _position, _buffer, 0, unread);
        _position = 0;
        _end = unread;
#if NET
        var read = await _json.ReadAsync(_buffer.AsMemory(_end), cancellationToken).ConfigureAwait(false);
#else
        var read = await _json.ReadAsync(_buffer, _end, _buffer.Length - _end, cancellationToken).ConfigureAwait(false);
#endif
        _end += read;
        _total += read;
        if (_total > FlatFileLimits.MaxJsonLength)
            return false;
        return read != 0;
    }

    private static bool Once(ref bool seen)
    {
        var first = !seen;
        seen = true;
        return first;
    }

    private bool Invalid(string message)
    {
        _error ??= new SerializationError(message);
        return false;
    }
}

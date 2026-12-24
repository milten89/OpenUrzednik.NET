using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Json;

/// <summary>
/// Decodes the ministry's JSON into a binary day file in one pass (ADR-0027), reading it with <see cref="Utf8JsonReader"/> over a
/// bounded buffer: <c>naglowek</c> (<c>dataGenerowaniaDanych</c> <c>"yyyymmdd"</c>, <c>liczbaTransformacji</c> as a string or a
/// number), <c>skrotyPodatnikowCzynnych</c>, <c>skrotyPodatnikowZwolnionych</c> (128 hex digits each, strictly ascending) and
/// <c>maski</c>, in any order; other properties are skipped.
/// </summary>
/// <remarks>
/// <para>
/// Each read of the stream is followed by one pass of the reader over the buffer and one write of the hashes it decoded, so the loop
/// ends with the stream. Values are checked on their raw text (<see cref="Utf8JsonReader.ValueSpan"/>): the ministry never escapes a
/// digit or a letter, and an escaped value's raw text holds a backslash, which no check accepts, so it is rejected without unescaping.
/// </para>
/// <para>
/// JSON that can't be read or breaks the format or a limit is a <see cref="SerializationError"/>; a list out of order is a
/// <see cref="WhiteListFlatFileNotSortedError"/> and another day a <see cref="WhiteListFlatFileDateMismatchError"/>. On a failure the
/// output file is deleted. I/O failures of the work directory propagate (ADR-0027).
/// </para>
/// </remarks>
internal sealed class JsonDayDecoder
{
    internal const int DefaultBufferLength = 64 * 1024;

    private const int HexLength = WhiteListFlatFileHash.Size * 2;

    private readonly DateOnly _expectedDate;
    private readonly long _maxListCount;
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP006:Implement IDisposable", Justification = "Borrowed: DecodeAsync creates the writer in a using that outlives the decoder.")]
    private readonly BinaryDayWriter _writer;
    // The hashes of one pass: as long as the read buffer, since each 64-byte hash takes at least 130 bytes of JSON.
    private readonly byte[] _stage;

    // The lists that started in the current buffer, each with the position in the stage of its first hash.
    private readonly List<(Property List, int Start)> _starts = [];
    private readonly List<string> _masks = [];
    private JsonReaderState _readerState;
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
    private OpenUrzednikError? _error;

    private JsonDayDecoder(DateOnly expectedDate, long maxListCount, BinaryDayWriter writer, int bufferLength)
    {
        _expectedDate = expectedDate;
        _maxListCount = maxListCount;
        _writer = writer;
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
        return await decoder.RunAsync(json, settings.BufferLength, settings.MaxLength, cancellationToken).ConfigureAwait(false);
    }

    private static OpenUrzednikResult<BinaryDayInfo> Fail(OpenUrzednikError error) => new(error);

    private async Task<OpenUrzednikResult<BinaryDayInfo>> RunAsync(Stream json, int bufferLength, long maxLength, CancellationToken cancellationToken)
    {
        var buffer = new byte[bufferLength];
        var start = 0;
        var end = 0;
        long total = 0;
        var final = false;
        while (!final)
        {
            // What the last pass couldn't read yet (an incomplete token) moves to the start, and the stream fills the rest.
            buffer.AsSpan(start, end - start).CopyTo(buffer);
            end -= start;
            if (end == bufferLength)
                return Fail(new SerializationError("The flat file's JSON has a value longer than the decoder's buffer."));

            var read = await json.ReadAsync(buffer.AsMemory(end, bufferLength - end), cancellationToken).ConfigureAwait(false);
            final = read == 0;
            end += read;
            total += read;
            if (total > maxLength)
                return Fail(new SerializationError("The flat file's JSON is longer than the limit."));

            bool processed;
            try
            {
                processed = Process(buffer.AsSpan(0, end), final, out start);
            }
            catch (JsonException exception)
            {
                return Fail(new SerializationError("The flat file's JSON can't be read.", exception));
            }

            // A failed pass leaves its error in _error, as does a list out of order.
            if (!processed || !await FlushAsync(cancellationToken).ConfigureAwait(false))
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

    // Reads every token that is whole in the data; false when one fails, with its error in _error.
    private bool Process(ReadOnlySpan<byte> data, bool final, out int consumed)
    {
        var reader = new Utf8JsonReader(data, final, _readerState);
        var processed = true;
        while (processed && reader.Read())
            processed = Handle(ref reader);

        _readerState = reader.CurrentState;
        consumed = (int)reader.BytesConsumed;
        return processed;
    }

    private bool Handle(ref Utf8JsonReader reader)
    {
        switch (_context)
        {
            case Context.Start:
                if (reader.TokenType != JsonTokenType.StartObject)
                    return Invalid("The flat file's JSON isn't an object.");
                _context = Context.Root;
                return true;
            case Context.Root:
                // The root object's end needs nothing; the reader rejects anything after it.
                if (reader.TokenType == JsonTokenType.EndObject)
                    return true;

                _property = RootProperty(ref reader);
                _context = Context.RootValue;
                return true;
            case Context.RootValue:
                return StartRootValue(ref reader);
            case Context.Header:
                return HandleHeader(ref reader);
            case Context.HeaderValue:
                return HandleHeaderValue(ref reader);
            case Context.List:
                return HandleHash(ref reader);
            case Context.Masks:
                return HandleMask(ref reader);
            default:
                // Context.Skip: the value of a property the decoder doesn't use ends at the depth it started at.
                if (reader.CurrentDepth == _skipDepth && reader.TokenType is JsonTokenType.EndObject or JsonTokenType.EndArray)
                    _context = _skipReturn;
                return true;
        }
    }

    private static Property RootProperty(ref Utf8JsonReader reader)
    {
        if (reader.ValueTextEquals("naglowek"u8))
            return Property.Header;
        if (reader.ValueTextEquals("skrotyPodatnikowCzynnych"u8))
            return Property.Active;
        if (reader.ValueTextEquals("skrotyPodatnikowZwolnionych"u8))
            return Property.Exempt;
        if (reader.ValueTextEquals("maski"u8))
            return Property.Masks;
        return Property.Other;
    }

    private bool StartRootValue(ref Utf8JsonReader reader)
    {
        switch (_property)
        {
            case Property.Header:
                if (!First(ref _seenHeader) || reader.TokenType != JsonTokenType.StartObject)
                    return Invalid("The flat file's JSON has no single header object.");
                _context = Context.Header;
                return true;
            case Property.Active:
                if (!First(ref _seenActive) || reader.TokenType != JsonTokenType.StartArray)
                    return Invalid("The flat file's JSON has no single array of active taxpayers.");
                return StartList(Property.Active);
            case Property.Exempt:
                if (!First(ref _seenExempt) || reader.TokenType != JsonTokenType.StartArray)
                    return Invalid("The flat file's JSON has no single array of exempt taxpayers.");
                return StartList(Property.Exempt);
            case Property.Masks:
                if (!First(ref _seenMasks) || reader.TokenType != JsonTokenType.StartArray)
                    return Invalid("The flat file's JSON has no single array of masks.");
                _context = Context.Masks;
                return true;
            default:
                return Skip(ref reader, Context.Root);
        }
    }

    private bool StartList(Property list)
    {
        _starts.Add((list, _staged));
        _listCount = 0;
        _context = Context.List;
        return true;
    }

    private bool HandleHeader(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.EndObject)
        {
            if (!_seenDate || !_seenTransformationCount)
                return Invalid("The flat file's JSON header lacks the date or the number of rounds.");
            _context = Context.Root;
            return true;
        }

        _property = reader.ValueTextEquals("dataGenerowaniaDanych"u8) ? Property.Date
            : reader.ValueTextEquals("liczbaTransformacji"u8) ? Property.TransformationCount
            : Property.Other;
        _context = Context.HeaderValue;
        return true;
    }

    private bool HandleHeaderValue(ref Utf8JsonReader reader)
    {
        switch (_property)
        {
            case Property.Date:
                return ReadDate(ref reader);
            case Property.TransformationCount:
                if (!First(ref _seenTransformationCount) || !TryGetCount(ref reader, out _transformationCount)
                    || _transformationCount < FlatFileLimits.MinTransformationCount || _transformationCount > FlatFileLimits.MaxTransformationCount)
                {
                    return Invalid("The flat file's JSON header has no single valid number of rounds.");
                }

                _context = Context.Header;
                return true;
            default:
                return Skip(ref reader, Context.Header);
        }
    }

    private bool ReadDate(ref Utf8JsonReader reader)
    {
        // The number is declared before the condition, so mutation testing can change the condition (ADR-0028, /stryker section 5).
        var number = 0;
        var digits = First(ref _seenDate) && TryGetDigits(ref reader, out number);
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

    private bool HandleHash(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.EndArray)
        {
            _context = Context.Root;
            return true;
        }

        if (_listCount == _maxListCount)
            return Invalid("A list of the flat file's JSON is longer than the limit.");
        if (reader.TokenType != JsonTokenType.String || reader.ValueSpan.Length != HexLength
            || Convert.FromHexString(reader.ValueSpan, _stage.AsSpan(_staged * WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size), out _, out _)
                != OperationStatus.Done)
        {
            return Invalid("A list of the flat file's JSON holds a value that isn't a hash of 128 hex digits.");
        }

        _staged++;
        _listCount++;
        return true;
    }

    private bool HandleMask(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.EndArray)
        {
            _context = Context.Root;
            return true;
        }

        if (_masks.Count == FlatFileLimits.MaxMaskCount)
            return Invalid("The flat file's JSON has more masks than the limit.");
        if (reader.TokenType != JsonTokenType.String || !DayMasks.IsValid(reader.ValueSpan))
            return Invalid("The flat file's JSON holds a mask that isn't 26 digits, X or Y.");

        _masks.Add(reader.GetString()!);
        return true;
    }

    private bool Skip(ref Utf8JsonReader reader, Context returnTo)
    {
        if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
        {
            _skipDepth = reader.CurrentDepth;
            _skipReturn = returnTo;
            _context = Context.Skip;
            return true;
        }

        _context = returnTo;
        return true;
    }

    // A date written as "yyyymmdd".
    private static bool TryGetDigits(ref Utf8JsonReader reader, out int value)
    {
        value = 0;
        return reader.TokenType == JsonTokenType.String && reader.ValueSpan.Length == 8 && DayDate.TryParseDigits(reader.ValueSpan, out value);
    }

    // The number of rounds: "5000" in the files so far, or a plain number.
    private static bool TryGetCount(ref Utf8JsonReader reader, out int value)
    {
        if (reader.TokenType == JsonTokenType.Number)
            return reader.TryGetInt32(out value);

        value = 0;
        return reader.TokenType == JsonTokenType.String && DayDate.TryParseDigits(reader.ValueSpan, out value);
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
}

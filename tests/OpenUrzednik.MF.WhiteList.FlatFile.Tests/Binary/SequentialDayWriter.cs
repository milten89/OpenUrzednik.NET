using System.Diagnostics.CodeAnalysis;
using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

/// <summary>
/// The reference of <c>BinaryDayWriter</c>'s output and the baseline of the writer benchmark (#484): the writer as it was before it
/// coalesced the lists into blocks, which wrote each chunk to the file as it came (one unbuffered write per batch), an exempt list that
/// came first through a side file. Its files are what the block writer's must equal byte for byte. One file, compiled into the tests
/// and, as a link, into <c>benchmarks/OpenUrzednik.Benchmarks</c> (<c>WriterAlternatives</c>).
/// </summary>
internal sealed class SequentialDayWriter(string path) : IDisposable
{
    private readonly FileStream _file = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.Asynchronous);
    private readonly BlockTableBuilder _blocks = new(0);
    private FileStream? _side;
    private SortedHashScanner? _scanner;
    private Stream? _target;

    internal SortedHashScanner Active { get; } = new();

    internal SortedHashScanner Exempt { get; } = new();

    internal void BeginActive()
    {
        _file.Position = BinaryDayFormat.HeaderLength;
        _scanner = Active;
        _target = _file;
    }

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP003:Dispose previous before re-assigning", Justification = "The side file is created once, when the exempt list comes first: nothing is assigned before.")]
    internal void BeginExempt()
    {
        if (_scanner is null)
        {
            _side = new FileStream(path + ".exempt", FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1,
                FileOptions.Asynchronous | FileOptions.DeleteOnClose);
            _target = _side;
        }

        _scanner = Exempt;
    }

    internal async ValueTask WriteAsync(byte[] hashes, int offset, int length)
    {
        _scanner!.Add(hashes.AsSpan(offset, length));
        if (_target == _file)
            _blocks.Append(hashes.AsSpan(offset, length));
        await WriteToAsync(_target!, hashes, offset, length).ConfigureAwait(false);
    }

    internal async Task<BinaryDayInfo> CompleteAsync(DateOnly date, int transformationCount, IReadOnlyList<string> masks)
    {
        var buffer = new byte[BinaryDayFormat.IndexLength];
        if (_side is not null)
        {
            _side.Position = 0;
            int read;
            while ((read = await ReadFromAsync(_side, buffer).ConfigureAwait(false)) != 0)
                await AppendAsync(buffer, read).ConfigureAwait(false);
        }

        Active.WriteIndex(buffer);
        await AppendAsync(buffer, BinaryDayFormat.IndexLength).ConfigureAwait(false);
        Exempt.WriteIndex(buffer);
        await AppendAsync(buffer, BinaryDayFormat.IndexLength).ConfigureAwait(false);
        for (var i = 0; i < masks.Count; i++)
            Encoding.ASCII.GetBytes(masks[i], 0, BinaryDayFormat.MaskLength, buffer, i * BinaryDayFormat.MaskLength);
        await AppendAsync(buffer, masks.Count * BinaryDayFormat.MaskLength).ConfigureAwait(false);

        var headerFields = new BinaryDayHeader(date, transformationCount, Active.Count, Exempt.Count, masks.Count);
        var layout = headerFields.Layout;
        var padding = (int)(layout.TableOffset - layout.MasksEnd);
        Array.Clear(buffer, 0, padding);
        await AppendAsync(buffer, padding).ConfigureAwait(false);
        var table = _blocks.ToTable();
        await WriteToAsync(_file, table, 0, table.Length).ConfigureAwait(false);

        var header = new byte[BinaryDayFormat.HeaderLength];
        headerFields.Write(header);
        BlockTable.Checksum(header, table, header.AsSpan(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength));
        _file.Position = 0;
        await WriteToAsync(_file, header, 0, header.Length).ConfigureAwait(false);

        // As the package's writer does (#498): the whole file goes to the disk, so both sides of the comparison pay for it.
#pragma warning disable CA1849 // .NET has no asynchronous flush to the disk.
        _file.Flush(flushToDisk: true);
#pragma warning restore CA1849
        return new BinaryDayInfo(date, transformationCount, Active.Count, Exempt.Count, masks);
    }

    public void Dispose()
    {
        _side?.Dispose();
        _file.Dispose();
    }

    private async ValueTask AppendAsync(byte[] bytes, int length)
    {
        _blocks.Append(bytes.AsSpan(0, length));
        await WriteToAsync(_file, bytes, 0, length).ConfigureAwait(false);
    }

    // The array overloads of netstandard2.0 and .NET Framework, the memory ones elsewhere (CA1835).
    private static Task WriteToAsync(Stream stream, byte[] bytes, int offset, int length)
#if NET
        => stream.WriteAsync(bytes.AsMemory(offset, length)).AsTask();
#else
        => stream.WriteAsync(bytes, offset, length);
#endif

    private static Task<int> ReadFromAsync(Stream stream, byte[] buffer)
#if NET
        => stream.ReadAsync(buffer.AsMemory()).AsTask();
#else
        => stream.ReadAsync(buffer, 0, buffer.Length);
#endif
}

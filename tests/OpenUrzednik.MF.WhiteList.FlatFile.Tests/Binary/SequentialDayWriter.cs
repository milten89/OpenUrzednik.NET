using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

/// <summary>
/// The reference of <c>BinaryDayWriter</c>'s output (#484): the writer as it was before it coalesced the lists into blocks (#506), which
/// wrote each chunk to the file as it came, an exempt list that came first through a side file. Its files are what the block writer's
/// must equal byte for byte.
/// </summary>
internal sealed class SequentialDayWriter(string path) : IDisposable
{
    private readonly FileStream _file = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.Asynchronous);
    private readonly BlockTableBuilder _blocks = new(0);
    private readonly FileStream _side = new(path + ".exempt", FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1,
        FileOptions.Asynchronous | FileOptions.DeleteOnClose);

    private bool _sideUsed;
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

    internal void BeginExempt()
    {
        if (_scanner is null)
        {
            _sideUsed = true;
            _target = _side;
        }

        _scanner = Exempt;
    }

    internal async ValueTask WriteAsync(byte[] hashes, int offset, int length)
    {
        _scanner!.Add(hashes.AsSpan(offset, length));
        if (_target == _file)
            _blocks.Append(hashes.AsSpan(offset, length));
        await _target!.WriteAsync(hashes.AsMemory(offset, length));
    }

    internal async Task CompleteAsync(DateOnly date, int transformationCount, IReadOnlyList<string> masks)
    {
        var buffer = new byte[BinaryDayFormat.IndexLength];
        if (_sideUsed)
        {
            _side.Position = 0;
            int read;
            while ((read = await _side.ReadAsync(buffer.AsMemory())) != 0)
                await AppendAsync(buffer, read);
        }

        Active.WriteIndex(buffer);
        await AppendAsync(buffer, BinaryDayFormat.IndexLength);
        Exempt.WriteIndex(buffer);
        await AppendAsync(buffer, BinaryDayFormat.IndexLength);
        for (var i = 0; i < masks.Count; i++)
            Encoding.ASCII.GetBytes(masks[i], 0, BinaryDayFormat.MaskLength, buffer, i * BinaryDayFormat.MaskLength);
        await AppendAsync(buffer, masks.Count * BinaryDayFormat.MaskLength);

        var headerFields = new BinaryDayHeader(date, transformationCount, Active.Count, Exempt.Count, masks.Count);
        var layout = headerFields.Layout;
        var padding = (int)(layout.TableOffset - layout.MasksEnd);
        Array.Clear(buffer, 0, padding);
        await AppendAsync(buffer, padding);
        var table = _blocks.ToTable();
        await _file.WriteAsync(table.AsMemory());

        var header = new byte[BinaryDayFormat.HeaderLength];
        headerFields.Write(header);
        BlockTable.Checksum(header, table, header.AsSpan(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength));
        _file.Position = 0;
        await _file.WriteAsync(header.AsMemory());
    }

    public void Dispose()
    {
        _side.Dispose();
        _file.Dispose();
    }

    private async ValueTask AppendAsync(byte[] bytes, int length)
    {
        _blocks.Append(bytes.AsSpan(0, length));
        await _file.WriteAsync(bytes.AsMemory(0, length));
    }
}

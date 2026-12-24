using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Data;

/// <summary>
/// The header of a binary day file (<see cref="BinaryDayFormat"/>), read without checking the content: the stores and the benchmarks
/// open a file <c>prepare</c> and <c>verify</c> already checked with <see cref="BinaryDayValidator"/>.
/// </summary>
internal sealed class DayFile
{
    private DayFile(string path, BinaryDayHeader header, IReadOnlyList<string> masks)
    {
        Path = path;
        Header = header;
        Layout = header.Layout;
        Masks = masks;
    }

    internal string Path { get; }

    internal BinaryDayHeader Header { get; }

    internal BinaryDayLayout Layout { get; }

    internal long ActiveCount => Header.ActiveCount;

    internal long ExemptCount => Header.ExemptCount;

    internal IReadOnlyList<string> Masks { get; }

    /// <summary>Where a list's hashes start.</summary>
    internal long ListOffset(WhiteListFlatFileList list) => list == WhiteListFlatFileList.Active ? BinaryDayFormat.ActiveListOffset : Layout.ExemptListOffset;

    internal long Count(WhiteListFlatFileList list) => list == WhiteListFlatFileList.Active ? ActiveCount : ExemptCount;

    /// <summary>Where a list's prefix index starts.</summary>
    internal long IndexOffset(WhiteListFlatFileList list) => list == WhiteListFlatFileList.Active ? Layout.ActiveIndexOffset : Layout.ExemptIndexOffset;

    internal static DayFile Open(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var header = new byte[BinaryDayFormat.HeaderLength];
        ReadExactly(file, header, header.Length);
        var invalid = BinaryDayHeader.TryRead(header, out var read);
        if (invalid is not null)
            throw new InvalidOperationException($"{path} has an invalid header ({invalid}): run prepare again.");

        var masks = new string[read.MaskCount];
        var maskBytes = new byte[read.MaskCount * BinaryDayFormat.MaskLength];
        file.Position = read.Layout.MasksOffset;
        ReadExactly(file, maskBytes, maskBytes.Length);
        for (var i = 0; i < masks.Length; i++)
            masks[i] = Encoding.ASCII.GetString(maskBytes, i * BinaryDayFormat.MaskLength, BinaryDayFormat.MaskLength);

        return new DayFile(path, read, masks);
    }

    /// <summary>Reads a whole list's bytes (64 per hash) into one array.</summary>
    internal byte[] ReadListBytes(WhiteListFlatFileList list)
    {
        var bytes = new byte[Count(list) * WhiteListFlatFileHash.Size];
        using var file = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 20);
        file.Position = ListOffset(list);
        ReadExactly(file, bytes, bytes.Length);
        return bytes;
    }

    /// <summary>A reader of a list through the package's own reader over this file (it doesn't delete the file, unlike a day).</summary>
    internal WhiteListFlatFileHashReader OpenReader(WhiteListFlatFileList list, int bufferLength = WhiteListFlatFileHashReader.DefaultBufferLength)
    {
        var path = Path;
        return new WhiteListFlatFileHashReader(() => OpenForReader(path), ListOffset(list), Count(list), 0, bufferLength);
    }

    /// <summary>Opens a file as the package's reader does: unbuffered (its own buffer), asynchronous.</summary>
    internal static FileStream OpenForReader(string path)
        => new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1, FileOptions.Asynchronous);

    /// <summary>Reads a whole list into hashes through the package's reader.</summary>
    internal async Task<WhiteListFlatFileHash[]> ReadHashesAsync(WhiteListFlatFileList list)
    {
        var hashes = new WhiteListFlatFileHash[Count(list)];
        using var reader = OpenReader(list);
        var done = 0;
        int read;
        while ((read = await reader.ReadAsync(hashes.AsMemory(done, Math.Min(4096, hashes.Length - done))).ConfigureAwait(false)) != 0)
            done += read;
        if (done != hashes.Length)
            throw new InvalidOperationException(FormattableString.Invariant($"The reader returned {done} hashes of {hashes.Length}."));
        return hashes;
    }

    internal static void ReadExactly(Stream stream, byte[] buffer, int count)
    {
        var done = 0;
        while (done < count)
        {
            var read = stream.Read(buffer, done, count - done);
            if (read == 0)
                throw new EndOfStreamException("The file ends early.");
            done += read;
        }
    }
}

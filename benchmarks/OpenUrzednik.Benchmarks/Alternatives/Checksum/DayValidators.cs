using System.IO.Hashing;
using System.Security.Cryptography;

using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Alternatives.Checksum;

/// <summary>The checksum a binary day file could carry.</summary>
public enum DayChecksum
{
    /// <summary>No checksum: the checks only.</summary>
    None,

    /// <summary>SHA-256, format v1's.</summary>
    Sha256,

    /// <summary>SHA-512: faster than SHA-256 on 64-bit CPUs without SHA extensions.</summary>
    Sha512,

    /// <summary>XXH128 (System.IO.Hashing, benchmark-only): not cryptographic, catches damage but not tampering.</summary>
    XxHash128,
}

/// <summary>What <see cref="DayValidators.RunAsync"/> found.</summary>
internal sealed class DayCheck
{
    internal byte[] Checksum { get; set; } = [];

    internal bool ChecksumMatches { get; set; }

    internal SortedHashScanner Active { get; } = new();

    internal SortedHashScanner Exempt { get; } = new();

    internal bool IndexesValid { get; set; } = true;

    internal bool MasksValid { get; set; } = true;

    internal bool Checked { get; set; }

    // What the package's validator accepts: SHA-256 that matches, sorted lists, valid indexes and masks.
    internal bool IsValid => ChecksumMatches && (!Checked || ChecksPass);

    private bool ChecksPass => Active.IsSorted && Exempt.IsSorted && IndexesValid && MasksValid;
}

/// <summary>
/// Prototypes of the binary day file's validator (#464, step 6): the package's checks (SHA-256 of the file, both lists sorted, both
/// indexes, the masks) with another checksum, a larger buffer, and the checksum and the checks of each chunk on two threads while the
/// next chunk is read. The header is read and checked as the package does; the checksum covers <c>[4096, end)</c> and then the header's
/// first 96 bytes, as format v1's.
/// </summary>
internal static class DayValidators
{
    internal const int DefaultBuffer = 1 << 20;

    private enum Region
    {
        Active,
        Exempt,
        ActiveIndex,
        ExemptIndex,
        Masks,
    }

    /// <summary>
    /// Runs the checksum (unless <see cref="DayChecksum.None"/>) and the checks (when <paramref name="check"/>); <paramref name="blocks"/>
    /// (#505) gets the same bytes, <c>[4096, end)</c>, with the checksum.
    /// </summary>
    internal static async Task<DayCheck> RunAsync(string path, DayChecksum checksum, bool check, bool parallel, int bufferLength,
        Integrity.BlockTableBuilder? blocks = null)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var header = new byte[BinaryDayFormat.HeaderLength];
        var read = await ReadHeaderAsync(file, header).ConfigureAwait(false);

        var result = new DayCheck { Checked = check };
        using var hasher = Hasher.Create(checksum, blocks);
        var expectedIndex = check ? new byte[BinaryDayFormat.IndexLength] : [];
        var buffers = new[] { new byte[bufferLength], new byte[bufferLength] };
        var pending = Task.CompletedTask;
        var turn = 0;
        foreach (var (region, length) in Regions(read))
        {
            var remaining = length;
            while (remaining != 0)
            {
                // An index is checked whole, so it's one chunk.
                var chunk = (int)Math.Min(remaining, IsIndex(region) ? BinaryDayFormat.IndexLength : bufferLength);
                var buffer = buffers[turn];
                turn ^= 1;
                await ReadFullAsync(file, buffer, chunk).ConfigureAwait(false);
                if (parallel)
                {
                    // The previous chunk's work ends before this chunk's starts: the checksum and the scanners see the chunks in order, and
                    // the buffer read next (the previous chunk's) is free.
                    await pending.ConfigureAwait(false);
#pragma warning disable CA2025 // The pending task is awaited (before the next chunk and again after the loop) while the hasher, which is disposed at the method's end, is still alive.
                    pending = StartChunkWork(hasher, check, result, region, buffer, chunk, expectedIndex);
#pragma warning restore CA2025
                }
                else
                {
                    RunChunkWork(hasher, check, result, region, buffer, chunk, expectedIndex);
                }

                remaining -= chunk;
            }
        }

        await pending.ConfigureAwait(false);
        FinishChecksum(result, hasher, header, checksum);
        return result;
    }

    private static bool IsIndex(Region region) => region is Region.ActiveIndex or Region.ExemptIndex;

    // The header is read and checked as the package does; returns it parsed.
    private static async Task<BinaryDayHeader> ReadHeaderAsync(FileStream file, byte[] header)
    {
        await ReadFullAsync(file, header, header.Length).ConfigureAwait(false);
        if (BinaryDayHeader.TryRead(header, out var read) is { } field)
            throw new InvalidDataException("The binary day file's header is invalid: " + field);
        if (file.Length != read.Layout.FileLength)
            throw new InvalidDataException("The binary day file's length doesn't match its header.");
        return read;
    }

    // One chunk's checksum and checks, each on a thread of its own.
    private static Task StartChunkWork(Hasher? hasher, bool check, DayCheck result, Region region, byte[] buffer, int chunk, byte[] expectedIndex)
    {
        var hashTask = hasher is null ? Task.CompletedTask : Task.Run(() => hasher.Append(buffer, chunk));
        var checkTask = check ? Task.Run(() => Check(result, region, buffer, chunk, expectedIndex)) : Task.CompletedTask;
        return Task.WhenAll(hashTask, checkTask);
    }

    // One chunk's checksum and checks, on the caller's thread.
    private static void RunChunkWork(Hasher? hasher, bool check, DayCheck result, Region region, byte[] buffer, int chunk, byte[] expectedIndex)
    {
        hasher?.Append(buffer, chunk);
        if (check)
            Check(result, region, buffer, chunk, expectedIndex);
    }

    private static void FinishChecksum(DayCheck result, Hasher? hasher, byte[] header, DayChecksum checksum)
    {
        if (hasher is not null)
        {
            hasher.Append(header, BinaryDayFormat.ChecksumOffset);
            result.Checksum = hasher.Finish();
        }

        // Format v1 stores SHA-256 only; another checksum is computed for its cost, as a changed format would store it.
        result.ChecksumMatches = checksum != DayChecksum.Sha256
            || header.AsSpan(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength).SequenceEqual(result.Checksum);
    }

    /// <summary>The checksum of format v1's bytes (<c>[4096, end)</c> and the header's first 96 bytes) from the whole file in memory.</summary>
    internal static byte[] Reference(byte[] file, DayChecksum checksum)
    {
        var bytes = new byte[file.Length - BinaryDayFormat.HeaderLength + BinaryDayFormat.ChecksumOffset];
        Buffer.BlockCopy(file, BinaryDayFormat.HeaderLength, bytes, 0, file.Length - BinaryDayFormat.HeaderLength);
        Buffer.BlockCopy(file, 0, bytes, file.Length - BinaryDayFormat.HeaderLength, BinaryDayFormat.ChecksumOffset);
        switch (checksum)
        {
            case DayChecksum.Sha256:
                return SHA256.HashData(bytes);
            case DayChecksum.Sha512:
                return SHA512.HashData(bytes);
            case DayChecksum.XxHash128:
                return XxHash128.Hash(bytes);
            default:
                return [];
        }
    }

    private static IEnumerable<(Region Region, long Length)> Regions(BinaryDayHeader header)
    {
        yield return (Region.Active, header.ActiveCount * WhiteListFlatFileHash.Size);
        yield return (Region.Exempt, header.ExemptCount * WhiteListFlatFileHash.Size);
        yield return (Region.ActiveIndex, BinaryDayFormat.IndexLength);
        yield return (Region.ExemptIndex, BinaryDayFormat.IndexLength);
        yield return (Region.Masks, (long)header.MaskCount * BinaryDayFormat.MaskLength);
    }

    private static void Check(DayCheck result, Region region, byte[] buffer, int length, byte[] expectedIndex)
    {
        switch (region)
        {
            case Region.Active:
                result.Active.Add(buffer.AsSpan(0, length));
                break;
            case Region.Exempt:
                result.Exempt.Add(buffer.AsSpan(0, length));
                break;
            case Region.ActiveIndex:
                result.Active.WriteIndex(expectedIndex);
                result.IndexesValid &= buffer.AsSpan(0, length).SequenceEqual(expectedIndex);
                break;
            case Region.ExemptIndex:
                result.Exempt.WriteIndex(expectedIndex);
                result.IndexesValid &= buffer.AsSpan(0, length).SequenceEqual(expectedIndex);
                break;
            default:
                // Masks may span chunks only past 40,000 of them (a 1 MiB buffer); the limit is 10,000.
                for (var offset = 0; offset + BinaryDayFormat.MaskLength <= length; offset += BinaryDayFormat.MaskLength)
                    result.MasksValid &= DayMasks.IsValid(buffer.AsSpan(offset, BinaryDayFormat.MaskLength));
                break;
        }
    }

    private static async Task ReadFullAsync(Stream stream, byte[] buffer, int count)
    {
        var done = 0;
        while (done < count)
        {
#if NET
            var read = await stream.ReadAsync(buffer.AsMemory(done, count - done)).ConfigureAwait(false);
#else
            var read = await stream.ReadAsync(buffer, done, count - done).ConfigureAwait(false);
#endif
            if (read == 0)
                throw new EndOfStreamException();
            done += read;
        }
    }

    // The checksum, and the block table of #505 when there is one (it gets the same chunks, on the same thread).
    private sealed class Hasher : IDisposable
    {
        private readonly IncrementalHash? _sha;
        private readonly XxHash128? _xx;
        private readonly Integrity.BlockTableBuilder? _blocks;

        private Hasher(IncrementalHash? sha, XxHash128? xx, Integrity.BlockTableBuilder? blocks)
        {
            _sha = sha;
            _xx = xx;
            _blocks = blocks;
        }

        internal static Hasher? Create(DayChecksum checksum, Integrity.BlockTableBuilder? blocks) => checksum switch
        {
            DayChecksum.Sha256 => new Hasher(IncrementalHash.CreateHash(HashAlgorithmName.SHA256), null, blocks),
            DayChecksum.Sha512 => new Hasher(IncrementalHash.CreateHash(HashAlgorithmName.SHA512), null, blocks),
            DayChecksum.XxHash128 => new Hasher(null, new XxHash128(), blocks),
            _ => blocks is null ? null : new Hasher(null, null, blocks),
        };

        internal void Append(byte[] buffer, int length)
        {
            if (_sha is not null)
                _sha.AppendData(buffer, 0, length);
            else
                _xx?.Append(buffer.AsSpan(0, length));
            _blocks?.Append(buffer.AsSpan(0, length));
        }

        internal byte[] Finish() => _sha?.GetHashAndReset() ?? _xx?.GetHashAndReset() ?? [];

        public void Dispose() => _sha?.Dispose();
    }
}

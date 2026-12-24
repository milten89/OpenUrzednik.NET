using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class MappedDayLookupTest : IDisposable
{
    private readonly TempDirectory _directory = new();

    // The most hashes one span holds: int.MaxValue / 64 bytes, 2^25 - 1.
    private const long MaxBucket = 33_554_431;

    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task OpenRead_DayFile_ReadsTheMappedFile()
    {
        // Arrange
        var (path, _, _) = await MinistryCopyAsync();
        using var lookup = MappedDayLookup.Open(path, ArchiveFixtures.Day).Value;

        // Act
        using var stream = lookup.OpenRead();
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, 81920, TestContext.Current.CancellationToken);

        // Assert
        copy.ToArray().ShouldBe(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(5, 9, 9)]
    [InlineData(0, MaxBucket, 1L << 26)]
    [InlineData(1, MaxBucket + 1, 1L << 26)]
    public void IsBucket_InsideTheListAndASpan_IsTrue(long start, long end, long count)
    {
        // Act & Assert
        MappedDayLookup.IsBucket(start, end, count).ShouldBeTrue();
    }

    [Theory]
    [InlineData(6, 5, 9)]
    [InlineData(5, 10, 9)]
    [InlineData(0, MaxBucket + 1, 1L << 26)]
    public void IsBucket_ReversedPastTheListOrTooLongForASpan_IsFalse(long start, long end, long count)
    {
        // Act & Assert
        MappedDayLookup.IsBucket(start, end, count).ShouldBeFalse();
    }
}

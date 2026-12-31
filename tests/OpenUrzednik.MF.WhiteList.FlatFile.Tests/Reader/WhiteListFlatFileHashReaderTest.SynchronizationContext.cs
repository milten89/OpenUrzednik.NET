using Bogus;

using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Reader;

// Library code awaits with ConfigureAwait(false): an import started on a UI or ASP.NET (.NET Framework) context never resumes on it.
public sealed partial class WhiteListFlatFileHashReaderTest
{
    [Fact]
    public async Task ReadAsync_InASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var (hashes, file) = List(faker, 4);
        var schedule = new YieldSchedule(1);
        using var reader = new WhiteListFlatFileHashReader(() => new YieldingStream(new TrickleStream(file, 70), schedule), Offset, 4, 0, 128);
        Task<int>? read = null;

        // Act
        var posts = await YieldSchedule.CountPostsAsync(
            () => read = reader.ReadAsync(new WhiteListFlatFileHash[4], TestContext.Current.CancellationToken).AsTask(), schedule);

        // Assert
        schedule.ContextAtYield.ShouldBeOfType<CountingSynchronizationContext>();
        posts.ShouldBe(0);
        (await read!).ShouldBe(hashes.Length);
    }
}

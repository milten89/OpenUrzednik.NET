using Bogus;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static System.FormattableString;
using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

// Library code awaits with ConfigureAwait(false): a check started on a UI or ASP.NET (.NET Framework) context never resumes on it.
// Each run makes one read late, so every await on the way to it starts on the caller's context.
public sealed partial class BinaryDayValidatorTest
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ValidateAsync_InASynchronizationContext_NeverResumesOnIt(bool secondThread)
    {
        // Arrange: the header, each list, each index, the masks, the zeros before the block table and the table are one read each.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);

        for (var yieldAt = 1; yieldAt <= 8; yieldAt++)
        {
            var schedule = new YieldSchedule(yieldAt);
            using var stream = new YieldingStream(new MemoryStream(file), schedule);
            Task<OpenUrzednikResult<BinaryDayInfo>>? validate = null;

            // Act
            var posts = await CountingSynchronizationContext.CountPostsAsync(
                () => validate = BinaryDayValidator.ValidateAsync(stream, SampleDay, secondThread, TestContext.Current.CancellationToken));

            // Assert
            posts.ShouldBe(0, Invariant($"read {yieldAt}"));
            (await validate!).IsSuccess.ShouldBeTrue();
            schedule.Calls.ShouldBe(8);
        }
    }
}

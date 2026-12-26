using Bogus;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static System.FormattableString;
using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Json;

// Library code awaits with ConfigureAwait(false): a decode started on a UI or ASP.NET (.NET Framework) context never resumes on it.
// Each run makes one read or write of the JSON or the files late, so every await on the way to it starts on the caller's context.
public sealed partial class JsonDayDecoderTest
{
    [Fact]
    public async Task DecodeAsync_InASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange: the exempt list first (the side file and its copy), the active one over several reads.
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 5);
        var exempt = SortedHashes(faker, 3);
        var json = Document(("naglowek", Header()), (ExemptName, List(exempt)), (ActiveName, List(active)), ("maski", Masks(Mask)));
        var counted = await DecodeOnContextAsync(json, new YieldSchedule(0));
        counted.Directory.Dispose();
        var calls = counted.Schedule.Calls;

        for (var yieldAt = 1; yieldAt <= calls; yieldAt++)
        {
            // Act
            var (posts, result, _, directory) = await DecodeOnContextAsync(json, new YieldSchedule(yieldAt));
            using var scope = directory;

            // Assert
            posts.ShouldBe(0, Invariant($"call {yieldAt} of {calls}"));
            result.IsSuccess.ShouldBeTrue();
            var (_, readActive, readExempt) = await ReadBackAsync(directory);
            readActive.ShouldBe(active);
            readExempt.ShouldBe(exempt);
        }

        calls.ShouldBeGreaterThan(10);
    }

    [Fact]
    public async Task DecodeAsync_UnsortedInASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 3);
        active[2] = active[0];
        var json = MinistryJson(active, []);
        var counted = await DecodeOnContextAsync(json, new YieldSchedule(0));
        counted.Directory.Dispose();
        var calls = counted.Schedule.Calls;

        for (var yieldAt = 1; yieldAt <= calls; yieldAt++)
        {
            // Act
            var (posts, result, _, directory) = await DecodeOnContextAsync(json, new YieldSchedule(yieldAt));
            using var scope = directory;

            // Assert
            posts.ShouldBe(0, Invariant($"call {yieldAt} of {calls}"));
            result.Errors.Single().ShouldBeOfType<WhiteListFlatFileNotSortedError>();
        }

        calls.ShouldBeGreaterThan(1);
    }

    private static async Task<(int Posts, OpenUrzednikResult<BinaryDayInfo> Result, YieldSchedule Schedule, TempDirectory Directory)> DecodeOnContextAsync(
        string json, YieldSchedule schedule)
    {
        var directory = new TempDirectory();
        using var source = new TrickleStream(System.Text.Encoding.UTF8.GetBytes(json), 300);
        using var stream = new YieldingStream(source, schedule);
        var settings = new DecoderSettings { BufferLength = 400, WrapFile = file => new YieldingStream(file, schedule) };
        Task<OpenUrzednikResult<BinaryDayInfo>>? decode = null;
        var posts = await CountingSynchronizationContext.CountPostsAsync(
            () => decode = JsonDayDecoder.DecodeAsync(stream, directory.File("day.bin"), SampleDay, settings, TestContext.Current.CancellationToken));
        return (posts, await decode!, schedule, directory);
    }
}

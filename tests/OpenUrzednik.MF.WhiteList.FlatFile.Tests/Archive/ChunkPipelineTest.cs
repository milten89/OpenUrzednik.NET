using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

// Shared helpers; tests are in one file per method. The threads here are the producer and the consumers of the pipeline, started with
// Task.Run: a test never waits for time to pass except where it must show that a call stays blocked (a real delay, TimeProvider.System).
public sealed partial class ChunkPipelineTest
{
    private const int BlockLength = 4;

    // How long a blocked call must stay blocked for a test to call it blocked: the real clock is the point, nothing else can show it.
    private static readonly TimeSpan BlockedFor = TimeSpan.FromMilliseconds(100);

    // Publishes a block of `BlockLength` bytes of `value`, or `length` of them.
    private static void Publish(ChunkPipeline pipeline, byte value, int length = BlockLength)
    {
        var chunk = pipeline.Rent();
        chunk.Buffer.AsSpan().Fill(value);
        pipeline.Publish(chunk, length);
    }

    // Takes every block of a consumer until the end, releasing each; the first byte of each block, in order.
    private static List<byte> TakeAll(ChunkPipeline pipeline, int consumer)
    {
        var values = new List<byte>();
        var chunk = pipeline.Take(consumer);
        while (chunk is not null)
        {
            values.Add(chunk.Buffer[0]);
            pipeline.Release(chunk);
            chunk = pipeline.Take(consumer);
        }

        return values;
    }

    // The task is still not complete after a real delay.
    private static async Task<bool> StaysIncompleteAsync(Task task)
    {
        var delay = Task.Delay(BlockedFor, TimeProvider.System, TestContext.Current.CancellationToken);
        return await Task.WhenAny(task, delay) == delay;
    }
}

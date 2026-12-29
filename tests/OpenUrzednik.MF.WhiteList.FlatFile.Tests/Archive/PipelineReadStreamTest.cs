using System.Security.Cryptography;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

// Shared helpers; tests are in one file per method.
public sealed partial class PipelineReadStreamTest
{
    private const int BlockLength = 4;

    // Publishes the bytes as blocks of at most BlockLength (a pool large enough for all of them) and completes the pipeline.
    private static ChunkPipeline Pipeline(byte[] content)
    {
        var pipeline = new ChunkPipeline(BlockLength, depth: (content.Length / BlockLength) + 2, TestContext.Current.CancellationToken);
        for (var offset = 0; offset < content.Length; offset += BlockLength)
        {
            var length = Math.Min(BlockLength, content.Length - offset);
            var chunk = pipeline.Rent();
            content.AsSpan(offset, length).CopyTo(chunk.Buffer);
            pipeline.Publish(chunk, length);
        }

        pipeline.Complete();
        return pipeline;
    }

    // Reads the stream to its end with buffers of `size` bytes; the lengths of the reads, and the bytes.
    private static (List<int> Reads, byte[] Bytes) ReadAll(Stream stream, int size)
    {
        var reads = new List<int>();
        var bytes = new List<byte>();
        var buffer = new byte[size];
        int read;
        while ((read = stream.Read(buffer, 0, size)) != 0)
        {
            reads.Add(read);
            bytes.AddRange(buffer.AsSpan(0, read).ToArray());
        }

        return (reads, bytes.ToArray());
    }

    // The hash the stream adds each block to, as the decoder's; most tests don't check it.
    private static IncrementalHash Sha512() => IncrementalHash.CreateHash(HashAlgorithmName.SHA512);

    private static byte[] Sequence(int length) => [.. Enumerable.Range(1, length).Select(value => (byte)value)];

    [Fact]
    public void Capabilities_Always_ReadOnlyForward()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, TestContext.Current.CancellationToken);
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

        // Act & Assert
        sut.CanRead.ShouldBeTrue();
        sut.CanSeek.ShouldBeFalse();
        sut.CanWrite.ShouldBeFalse();
    }

    [Fact]
    public void Members_NotSupported_Throw()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, TestContext.Current.CancellationToken);
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

        // Act & Assert
        Should.Throw<NotSupportedException>(() => sut.Length);
        Should.Throw<NotSupportedException>(() => sut.Position);
        Should.Throw<NotSupportedException>(() => sut.Position = 0);
        Should.Throw<NotSupportedException>(() => sut.Seek(0, SeekOrigin.Begin));
        Should.Throw<NotSupportedException>(() => sut.SetLength(0));
        Should.Throw<NotSupportedException>(() => sut.Write([1], 0, 1));
        Should.Throw<NotSupportedException>(sut.Flush);
    }
}

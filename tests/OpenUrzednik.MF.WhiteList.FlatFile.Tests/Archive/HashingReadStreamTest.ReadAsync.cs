using System.Security.Cryptography;

using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class HashingReadStreamTest
{
    [Fact]
    public async Task ReadAsync_Array_ReturnsTheContentAndHashesIt()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var content = Content(faker);

        // Act
        var (read, hash) = await ReadAllAsync(content,
            (sut, buffer, offset) => sut.ReadAsync(buffer, offset, buffer.Length - offset, TestContext.Current.CancellationToken));

        // Assert
        read.ShouldBe(content);
        hash.ShouldBe(Sha512(content));
    }

    [Fact]
    public async Task ReadAsync_Memory_ReturnsTheContentAndHashesIt()
    {
        // Arrange: the decoder's call (on netstandard2.0 through the polyfill, which takes the array overload).
        var faker = new Faker().WithConstantSeed();
        var content = Content(faker);

        // Act
        var (read, hash) = await ReadAllAsync(content,
            async (sut, buffer, offset) => await sut.ReadAsync(buffer.AsMemory(offset), TestContext.Current.CancellationToken));

        // Assert
        read.ShouldBe(content);
        hash.ShouldBe(Sha512(content));
    }

    [Fact]
    public async Task ReadAsync_ArrayWithCancelledToken_ThrowsBeforeReading()
    {
        // Arrange
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        using var inner = new TrickleStream(new byte[10], 10);
        using var sut = new HashingReadStream(inner, sha);

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sut.ReadAsync(new byte[10], 0, 10, new CancellationToken(canceled: true)));
        inner.Reads.ShouldBe(0);
    }

#if NET
    [Fact]
    public async Task ReadAsync_MemoryNotBackedByAnArray_Throws()
    {
        // Arrange: the decoder always reads into an array; any other memory is a programmer error.
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        using var inner = new TrickleStream(new byte[10], 10);
        using var sut = new HashingReadStream(inner, sha);
        using var manager = new UnmanagedMemory(10);

        // Act & Assert
        var exception = await Should.ThrowAsync<ArgumentException>(() => sut.ReadAsync(manager.Memory, TestContext.Current.CancellationToken).AsTask());
        exception.ParamName.ShouldBe("buffer");
        inner.Reads.ShouldBe(0);
    }

    // Memory that no array backs.
    private sealed class UnmanagedMemory(int length) : System.Buffers.MemoryManager<byte>
    {
        private readonly byte[] _bytes = new byte[length];

        public override Span<byte> GetSpan() => _bytes;

        public override System.Buffers.MemoryHandle Pin(int elementIndex = 0) => default;

        public override void Unpin()
        {
        }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP010:Call base.Dispose(disposing)", Justification = "MemoryManager<T>.Dispose(bool) is abstract: there is no base implementation to call.")]
        protected override void Dispose(bool disposing)
        {
        }
    }
#endif

    [Fact]
    public async Task ReadAsync_MemoryWithCancelledToken_ThrowsBeforeReading()
    {
        // Arrange
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        using var inner = new TrickleStream(new byte[10], 10);
        using var sut = new HashingReadStream(inner, sha);

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sut.ReadAsync(new byte[10].AsMemory(), new CancellationToken(canceled: true)).AsTask());
        inner.Reads.ShouldBe(0);
    }
}

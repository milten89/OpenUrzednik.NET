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
        hash.ShouldBe(SHA512.Create().ComputeHash(content));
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
        hash.ShouldBe(SHA512.Create().ComputeHash(content));
    }

    [Fact]
    public async Task ReadAsync_ArrayWithCancelledToken_ThrowsBeforeReading()
    {
        // Arrange
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        var inner = new TrickleStream(new byte[10], 10);
        using var sut = new HashingReadStream(inner, sha);

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sut.ReadAsync(new byte[10], 0, 10, new CancellationToken(canceled: true)));
        inner.Reads.ShouldBe(0);
    }

    [Fact]
    public async Task ReadAsync_MemoryWithCancelledToken_ThrowsBeforeReading()
    {
        // Arrange
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        var inner = new TrickleStream(new byte[10], 10);
        using var sut = new HashingReadStream(inner, sha);

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sut.ReadAsync(new byte[10].AsMemory(), new CancellationToken(canceled: true)).AsTask());
        inner.Reads.ShouldBe(0);
    }
}

using System.Diagnostics.CodeAnalysis;

using Bogus;

using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class HashingReadStreamTest
{
    [Fact]
    [SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The test checks the synchronous Read.")]
    public async Task Read_WholeContent_ReturnsItAndHashesIt()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var content = Content(faker);

        // Act
        var (read, hash) = await ReadAllAsync(content, (sut, buffer, offset) => Task.FromResult(sut.Read(buffer, offset, buffer.Length - offset)));

        // Assert
        read.ShouldBe(content);
        hash.ShouldBe(Sha512(content));
    }
}

using System.Security.Cryptography;

using Bogus;

using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class HashingReadStreamTest
{
    [Fact]
    public async Task Read_WholeContent_ReturnsItAndHashesIt()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var content = Content(faker);

        // Act
        var (read, hash) = await ReadAllAsync(content, (sut, buffer, offset) => Task.FromResult(sut.Read(buffer, offset, buffer.Length - offset)));

        // Assert
        read.ShouldBe(content);
        hash.ShouldBe(SHA512.Create().ComputeHash(content));
    }
}

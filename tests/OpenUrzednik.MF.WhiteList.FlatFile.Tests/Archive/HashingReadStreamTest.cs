using System.Security.Cryptography;

using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class HashingReadStreamTest
{
    // Reads the stream to its end with the given read, in pieces of at most 100 bytes, and returns what it read and the hash.
    private static async Task<(byte[] Read, byte[] Hash)> ReadAllAsync(byte[] content, Func<HashingReadStream, byte[], int, Task<int>> read)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        using var inner = new TrickleStream(content, 100);
        using var sut = new HashingReadStream(inner, sha);
        var buffer = new byte[content.Length + 10];
        var total = 0;
        int count;
        while ((count = await read(sut, buffer, total)) != 0)
            total += count;
        return (buffer.AsSpan(0, total).ToArray(), sha.GetHashAndReset());
    }

    private static byte[] Content(Faker faker) => faker.Random.Bytes(1_000);

    private static byte[] Sha512(byte[] content)
    {
        using var sha = SHA512.Create();
        return sha.ComputeHash(content);
    }

    [Fact]
    public void Capabilities_Always_ReadOnlyForward()
    {
        // Arrange
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        using var inner = new MemoryStream();
        using var sut = new HashingReadStream(inner, sha);

        // Act & Assert
        sut.CanRead.ShouldBeTrue();
        sut.CanSeek.ShouldBeFalse();
        sut.CanWrite.ShouldBeFalse();
    }
}

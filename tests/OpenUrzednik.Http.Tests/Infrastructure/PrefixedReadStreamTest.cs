using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.Http.Tests.Infrastructure;

// The stream serves the bytes already read (only the first prefixLength of the buffer), then reads the rest; a read never mixes the
// two, so each read below returns exactly one part.
public class PrefixedReadStreamTest
{
    private static readonly byte[] Prefix = [1, 2, 3, 4, 99, 99];
    private const int PrefixLength = 4;
    private static readonly byte[] Rest = [5, 6, 7];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Read_SmallBuffer_ServesThePrefixThenTheRestInSeparateReads()
    {
        // Arrange
        using var rest = new MemoryStream(Rest);
        using var sut = new PrefixedReadStream(Prefix, PrefixLength, rest);
        var buffer = new byte[5];

        // Act & Assert: the prefix in two reads (3 bytes, then the 1 left), then the rest, then its end.
        sut.Read(buffer, 1, 3).ShouldBe(3);
        buffer.ShouldBe(new byte[] { 0, 1, 2, 3, 0 });
        sut.Read(buffer, 0, 3).ShouldBe(1);
        buffer[0].ShouldBe((byte)4);
        sut.Read(buffer, 0, 5).ShouldBe(3);
        buffer.AsSpan(0, 3).ToArray().ShouldBe(Rest);
        sut.Read(buffer, 0, 5).ShouldBe(0);
    }

    // The array overload on purpose: netstandard2.0's reads come through it (HttpPolyfills), and so do CopyToAsync's.
#pragma warning disable CA1835 // The test calls the array overload on purpose, see above.
    [Fact]
    public async Task ReadAsync_ArrayOverload_ServesThePrefixThenTheRestInSeparateReads()
    {
        // Arrange
        using var rest = new MemoryStream(Rest);
        using var sut = new PrefixedReadStream(Prefix, PrefixLength, rest);
        var buffer = new byte[8];

        // Act & Assert
        (await sut.ReadAsync(buffer, 2, 8 - 2, Token)).ShouldBe(PrefixLength);
        buffer.AsSpan(2, PrefixLength).ToArray().ShouldBe(new byte[] { 1, 2, 3, 4 });
        (await sut.ReadAsync(buffer, 0, 8, Token)).ShouldBe(3);
        buffer.AsSpan(0, 3).ToArray().ShouldBe(Rest);
        (await sut.ReadAsync(buffer, 0, 8, Token)).ShouldBe(0);
    }
#pragma warning restore CA1835

#if NET
    [Fact]
    public async Task ReadAsync_MemoryOverload_ServesThePrefixThenTheRestInSeparateReads()
    {
        // Arrange
        using var rest = new MemoryStream(Rest);
        using var sut = new PrefixedReadStream(Prefix, PrefixLength, rest);
        var buffer = new byte[8];

        // Act & Assert
        (await sut.ReadAsync(buffer.AsMemory(0, 3), Token)).ShouldBe(3);
        buffer.AsSpan(0, 3).ToArray().ShouldBe(new byte[] { 1, 2, 3 });
        (await sut.ReadAsync(buffer.AsMemory(), Token)).ShouldBe(1);
        buffer[0].ShouldBe((byte)4);
        (await sut.ReadAsync(buffer.AsMemory(), Token)).ShouldBe(3);
        buffer.AsSpan(0, 3).ToArray().ShouldBe(Rest);
        (await sut.ReadAsync(buffer.AsMemory(), Token)).ShouldBe(0);
    }
#endif

    [Fact]
    public async Task ReadAsync_AfterThePrefix_PassesTheTokenToTheRest()
    {
        // Arrange
        using var source = new CancellationTokenSource();
        CancellationToken received = default;
        using var rest = new DelegateStream(
            canReadFunc: () => true,
            readAsyncFunc: (_, _, _, cancellationToken) =>
            {
                received = cancellationToken;
                return Task.FromResult(0);
            });
        using var sut = new PrefixedReadStream([], 0, rest);

        // Act: through the array overload, which every target has and the Memory overload reaches on .NET.
#pragma warning disable CA1835 // The array overload on purpose, as above.
        var read = await sut.ReadAsync(new byte[4], 0, 4, source.Token);
#pragma warning restore CA1835

        // Assert
        read.ShouldBe(0);
        received.ShouldBe(source.Token);
    }

    [Fact]
    public async Task CopyToAsync_EmptyPrefix_CopiesTheRest()
    {
        // Arrange
        using var rest = new MemoryStream(Rest);
        using var sut = new PrefixedReadStream(new byte[8], 0, rest);
        using var copy = new MemoryStream();

        // Act
        await sut.CopyToAsync(copy, 81920, Token);

        // Assert
        copy.ToArray().ShouldBe(Rest);
    }

    [Fact]
    public async Task CopyToAsync_PrefixAndRest_CopiesBoth()
    {
        // Arrange
        using var rest = new MemoryStream(Rest);
        using var sut = new PrefixedReadStream(Prefix, PrefixLength, rest);
        using var copy = new MemoryStream();

        // Act
        await sut.CopyToAsync(copy, 81920, Token);

        // Assert
        copy.ToArray().ShouldBe(new byte[] { 1, 2, 3, 4, 5, 6, 7 });
    }

    [Fact]
    public void Dispose_Always_LeavesTheRestOpen()
    {
        // Arrange
        using var rest = new MemoryStream(Rest);

        // Act
        using (var sut = new PrefixedReadStream(Prefix, PrefixLength, rest))
            sut.CanRead.ShouldBeTrue();

        // Assert
        rest.CanRead.ShouldBeTrue();
        rest.ReadByte().ShouldBe(5);
    }

    [Fact]
    public void Capabilities_Always_ReadOnlyAndForwardOnly()
    {
        // Arrange
        using var rest = new MemoryStream(Rest);
        using var sut = new PrefixedReadStream(Prefix, PrefixLength, rest);

        // Act & Assert
        sut.CanRead.ShouldBeTrue();
        sut.CanSeek.ShouldBeFalse();
        sut.CanWrite.ShouldBeFalse();
        Should.Throw<NotSupportedException>(() => sut.Length);
        Should.Throw<NotSupportedException>(() => sut.Position);
        Should.Throw<NotSupportedException>(() => sut.Position = 0);
        Should.Throw<NotSupportedException>(() => sut.Seek(0, SeekOrigin.Begin));
        Should.Throw<NotSupportedException>(() => sut.SetLength(0));
        Should.Throw<NotSupportedException>(() => sut.Write([1], 0, 1));
        Should.NotThrow(sut.Flush);
    }
}

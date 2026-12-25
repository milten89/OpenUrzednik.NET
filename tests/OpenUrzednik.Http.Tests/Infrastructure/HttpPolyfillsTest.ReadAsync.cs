// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.IO.Tests/Stream/Stream.ReadWriteSpan.cs
// .NET's tests of Stream.ReadAsync(Memory<byte>, CancellationToken), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.IO.Tests/Stream/Stream.ReadWriteSpan.cs:
// ReadAsyncMemory_WrapsArray_DelegatesToReadAsyncArray_Success and ReadAsyncMemory_WrapsNative_DelegatesToReadAsyncArrayWithPool_Success),
// the same cases for StreamReader.ReadAsync(Memory<char>, CancellationToken), and the cancellation the polyfills add (WaitAsync, see
// HttpPolyfills.cs): a cancelled token cancels the returned task, as .NET's network streams do.
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.Http.Tests.Infrastructure;

public partial class HttpPolyfillsTest
{
    [Fact]
    public async Task ReadAsync_StreamWithArrayMemory_ReadsThroughTheArrayOverload()
    {
        // Arrange
        var readInvoked = false;
        using var stream = new DelegateStream(
            canReadFunc: () => true,
            readAsyncFunc: (array, offset, count, _) =>
            {
                readInvoked = true;
                offset.ShouldBe(5);
                count.ShouldBe(20);
                for (var i = 0; i < 10; i++)
                    array[offset + i] = (byte)i;

                return Task.FromResult(10);
            });
        Memory<byte> totalMemory = new byte[30];
        var targetMemory = totalMemory.Slice(5, 20);

        // Act
        var read = await ReadAsync(stream, targetMemory, TestContext.Current.CancellationToken);

        // Assert
        read.ShouldBe(10);
        readInvoked.ShouldBeTrue();
        targetMemory.Span.Slice(0, 10).ToArray().ShouldBe([0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
        targetMemory.Span.Slice(10).ToArray().ShouldAllBe(b => b == 0);
    }

    [Fact]
    public async Task ReadAsync_StreamWithNonArrayMemory_ReadsThroughABufferAndCopies()
    {
        // Arrange
        var readInvoked = false;
        using var stream = new DelegateStream(
            canReadFunc: () => true,
            readAsyncFunc: (array, offset, count, _) =>
            {
                readInvoked = true;
                offset.ShouldBe(0);
                count.ShouldBe(20);
                for (var i = 0; i < 10; i++)
                    array[offset + i] = (byte)i;

                return Task.FromResult(10);
            });
        using var totalNativeMemory = new NonArrayMemoryManager<byte>(30);
        var targetMemory = totalNativeMemory.Memory.Slice(5, 20);

        // Act
        var read = await ReadAsync(stream, targetMemory, TestContext.Current.CancellationToken);

        // Assert
        read.ShouldBe(10);
        readInvoked.ShouldBeTrue();
        targetMemory.Span.Slice(0, 10).ToArray().ShouldBe([0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
    }

    [Fact]
    public async Task ReadAsync_StreamWithCancelledToken_ThrowsOperationCanceled()
    {
        // Arrange
        using var stream = new DelegateStream(canReadFunc: () => true, readFunc: (_, _, count) => count);

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(async () => await ReadAsync(stream, new byte[4], new CancellationToken(true)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadAsync_StreamReader_ReadsTheCharacters(bool nonArrayMemory)
    {
        // Arrange
        using var reader = new StreamReader(new MemoryStream("hello"u8.ToArray()));
        using var native = new NonArrayMemoryManager<char>(10);
        var buffer = nonArrayMemory ? native.Memory : new char[10];

        // Act
        var read = await ReadAsync(reader, buffer, TestContext.Current.CancellationToken);

        // Assert
        read.ShouldBe(5);
        buffer.Span.Slice(0, read).ToString().ShouldBe("hello");
    }

    [Fact]
    public async Task ReadAsync_StreamReaderWithCancelledToken_ThrowsOperationCanceled()
    {
        // Arrange
        using var reader = new StreamReader(new MemoryStream("hello"u8.ToArray()));

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(async () => await ReadAsync(reader, new char[10], new CancellationToken(true)));
    }

    // .NET's StreamReader.ReadAsync(Memory<char>, CancellationToken) checks for a closed reader before the token. The polyfill sees a
    // closed reader only where .NET Framework nulls its stream (HttpPolyfills.cs): on a modern runtime without NET (the netstandard-branch
    // tests) the token cancels first.
    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The closed reader is the case under test.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The reader must be closed before the call under test.")]
    public async Task ReadAsync_ClosedStreamReaderWithCancelledToken_ThrowsObjectDisposed()
    {
        // Arrange
        var reader = new StreamReader(new MemoryStream("hello"u8.ToArray()));
        reader.Dispose();

        // Act
        var exception = await Should.ThrowAsync<Exception>(async () => await ReadAsync(reader, new char[10], new CancellationToken(true)));

        // Assert
        if (ClosedReaderVisible)
            exception.ShouldBeOfType<ObjectDisposedException>();
        else
            exception.ShouldBeAssignableTo<OperationCanceledException>();
    }

#if NET
    private static bool ClosedReaderVisible => true;
#else
    private static bool ClosedReaderVisible => System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription.StartsWith(".NET Framework", StringComparison.Ordinal);
#endif
}

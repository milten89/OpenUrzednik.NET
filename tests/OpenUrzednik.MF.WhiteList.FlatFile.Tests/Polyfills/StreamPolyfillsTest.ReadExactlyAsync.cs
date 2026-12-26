// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.IO.Tests/Stream/Stream.ReadExactly.cs
// .NET's tests of Stream.ReadExactlyAsync(Memory<byte>, CancellationToken), ported from dotnet/runtime
// 
// (src/libraries/System.Runtime/tests/System.IO.Tests/Stream/Stream.ReadExactly.cs: the async, memory-overload parts of
// DelegatesToRead_Success, ReadPartialPageCorrectly, ReadEmptyBuffer, ThrowOnEndOfStream and CancellationTokenIsPassedThrough).
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Polyfills;

public partial class StreamPolyfillsTest
{
    [Theory]
    [InlineData(30)]
    [InlineData(25)]
    public async Task ReadExactlyAsync_ShortReads_FillsTheBuffer(int length)
    {
        // Arrange
        var readInvokedCount = 0;
        using var stream = new DelegateStream(canReadFunc: () => true, readFunc: (array, offset, count) =>
        {
            readInvokedCount++;
            var byteCount = Math.Min(count, 10);
            for (var i = 0; i < byteCount; i++)
                array[offset + i] = (byte)i;

            return byteCount;
        });
        var buffer = new byte[length];

        // Act
        await ReadExactlyAsync(stream, buffer, TestContext.Current.CancellationToken);

        // Assert
        readInvokedCount.ShouldBe(3);
        for (var i = 0; i < length; i++)
            buffer[i].ShouldBe((byte)(i % 10));
    }

    [Fact]
    public async Task ReadExactlyAsync_EmptyBuffer_DoesNotRead()
    {
        // Arrange
        var readInvokedCount = 0;
        using var stream = new DelegateStream(canReadFunc: () => true, readFunc: (_, _, count) =>
        {
            readInvokedCount++;
            return Math.Min(count, 10);
        });

        // Act
        await ReadExactlyAsync(stream, Array.Empty<byte>(), TestContext.Current.CancellationToken);

        // Assert
        readInvokedCount.ShouldBe(0);
    }

    [Fact]
    public async Task ReadExactlyAsync_EndOfStream_ThrowsEndOfStreamException()
    {
        // Arrange
        var readInvokedCount = 0;
        using var stream = new DelegateStream(canReadFunc: () => true, readFunc: (array, offset, count) =>
        {
            readInvokedCount++;
            if (readInvokedCount != 1)
                return 0;

            var byteCount = Math.Min(count, 10);
            for (var i = 0; i < byteCount; i++)
                array[offset + i] = (byte)i;

            return byteCount;
        });

        // Act & Assert
        await Should.ThrowAsync<EndOfStreamException>(async () => await ReadExactlyAsync(stream, new byte[11], TestContext.Current.CancellationToken));
        readInvokedCount.ShouldBe(2);
    }

    [Fact]
    public async Task ReadExactlyAsync_CancelledToken_PassesItToTheRead()
    {
        // Arrange
        var readInvokedCount = 0;
        using var stream = new DelegateStream(
            canReadFunc: () => true,
            readAsyncFunc: (array, offset, count, cancellationToken) =>
            {
                readInvokedCount++;
                cancellationToken.ThrowIfCancellationRequested();
                var byteCount = Math.Min(count, 10);
                for (var i = 0; i < byteCount; i++)
                    array[offset + i] = (byte)i;

                return Task.FromResult(10);
            });
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(async () => await ReadExactlyAsync(stream, new byte[20], cts.Token));
        readInvokedCount.ShouldBe(1);
    }
}

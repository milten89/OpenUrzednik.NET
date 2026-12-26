// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.IO.Tests/Stream/Stream.ReadWriteSpan.cs
// .NET's tests of Stream.ReadAsync(Memory<byte>, CancellationToken), ported from dotnet/runtime
// 
// (src/libraries/System.Runtime/tests/System.IO.Tests/Stream/Stream.ReadWriteSpan.cs:
// ReadAsyncMemory_WrapsArray_DelegatesToReadAsyncArray_Success and
// ReadAsyncMemory_WrapsNative_DelegatesToReadAsyncArrayWithPool_Success). On net472 they run
// tests/OpenUrzednik.TestCommon/Polyfills/PlatformPolyfills.cs, on .NET the BCL's member.
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.Core.Tests.Polyfills;

public partial class StreamPolyfillsTest
{
    [Fact]
    public async Task ReadAsync_ArrayMemory_ReadsThroughTheArrayOverload()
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
        var read = await stream.ReadAsync(targetMemory, TestContext.Current.CancellationToken);

        // Assert
        read.ShouldBe(10);
        readInvoked.ShouldBeTrue();
        targetMemory.Span.Slice(0, 10).ToArray().ShouldBe([0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
        targetMemory.Span.Slice(10).ToArray().ShouldAllBe(b => b == 0);
    }

    [Fact]
    public async Task ReadAsync_NonArrayMemory_ReadsThroughAPooledBufferAndCopies()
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
        var read = await stream.ReadAsync(targetMemory, TestContext.Current.CancellationToken);

        // Assert
        read.ShouldBe(10);
        readInvoked.ShouldBeTrue();
        targetMemory.Span.Slice(0, 10).ToArray().ShouldBe([0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
    }
}

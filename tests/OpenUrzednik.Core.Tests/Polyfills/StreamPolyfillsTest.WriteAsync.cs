// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.IO.Tests/Stream/Stream.ReadWriteSpan.cs
// .NET's tests of Stream.WriteAsync(ReadOnlyMemory<byte>, CancellationToken), ported from dotnet/runtime
// 
// (src/libraries/System.Runtime/tests/System.IO.Tests/Stream/Stream.ReadWriteSpan.cs:
// WriteAsyncMemory_WrapsArray_DelegatesToWrite_Success and WriteAsyncMemory_WrapsNative_DelegatesToWrite_Success). On net472 they run
// tests/OpenUrzednik.TestCommon/Polyfills/PlatformPolyfills.cs, on .NET the BCL's member.
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.Core.Tests.Polyfills;

public partial class StreamPolyfillsTest
{
    [Fact]
    public async Task WriteAsync_ArrayMemory_WritesThroughTheArrayOverload()
    {
        // Arrange
        var writeInvoked = false;
        using var stream = new DelegateStream(
            canWriteFunc: () => true,
            writeAsyncFunc: (array, offset, count, _) =>
            {
                writeInvoked = true;
                offset.ShouldBe(2);
                count.ShouldBe(3);
                for (var i = 0; i < count; i++)
                    array[offset + i].ShouldBe((byte)i);

                return Task.CompletedTask;
            });
        Memory<byte> memory = new byte[10];
        memory.Span[3] = 1;
        memory.Span[4] = 2;

        // Act
        await stream.WriteAsync(memory.Slice(2, 3), TestContext.Current.CancellationToken);

        // Assert
        writeInvoked.ShouldBeTrue();
    }

    [Fact]
    public async Task WriteAsync_NonArrayMemory_WritesACopy()
    {
        // Arrange
        var writeInvoked = false;
        using var stream = new DelegateStream(
            canWriteFunc: () => true,
            writeAsyncFunc: (array, offset, count, _) =>
            {
                writeInvoked = true;
                offset.ShouldBe(0);
                count.ShouldBe(3);
                for (var i = 0; i < count; i++)
                    array[i].ShouldBe((byte)i);

                return Task.CompletedTask;
            });
        using var nativeMemory = new NonArrayMemoryManager<byte>(10);
        var memory = nativeMemory.Memory;
        memory.Span[2] = 0;
        memory.Span[3] = 1;
        memory.Span[4] = 2;

        // Act
        await stream.WriteAsync(memory.Slice(2, 3), TestContext.Current.CancellationToken);

        // Assert
        writeInvoked.ShouldBeTrue();
    }
}

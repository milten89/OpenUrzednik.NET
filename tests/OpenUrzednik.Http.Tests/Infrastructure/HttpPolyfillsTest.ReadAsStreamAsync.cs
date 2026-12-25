// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// No dotnet/runtime tests: .NET's tests of HttpContent.ReadAsStreamAsync(CancellationToken) need its handler internals; these check the contract the polyfill keeps.
// HttpContent.ReadAsStreamAsync(CancellationToken): .NET's tests of it need its handler internals, so these check the contract the
// polyfill keeps (netstandard2.0's token-less read, bounded by WaitAsync): the content's stream comes back, a buffered content's even
// with a cancelled token (as on .NET), and a cancelled token cancels a read that hasn't completed.
using Shouldly;

namespace OpenUrzednik.Http.Tests.Infrastructure;

public partial class HttpPolyfillsTest
{
    [Fact]
    public async Task ReadAsStreamAsync_Content_ReturnsItsBytes()
    {
        // Arrange
        using var content = new ByteArrayContent([1, 2, 3]);

        // Act
        using var stream = await ReadAsStreamAsync(content, TestContext.Current.CancellationToken);

        // Assert
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, 81920, TestContext.Current.CancellationToken);
        copy.ToArray().ShouldBe([1, 2, 3]);
    }

    [Fact]
    public async Task ReadAsStreamAsync_BufferedContentWithCancelledToken_ReturnsTheStream()
    {
        // Arrange: .NET returns a buffered content's stream without looking at the token; WaitAsync passes a completed read through.
        using var content = new ByteArrayContent([1, 2, 3]);

        // Act
        using var stream = await ReadAsStreamAsync(content, new CancellationToken(true));

        // Assert
        stream.Length.ShouldBe(3);
    }

#if !NET
    // The bound the polyfill adds (WaitAsync, see HttpPolyfills.cs): .NET's base HttpContent ignores the token while a custom content
    // serializes, so this case has no .NET counterpart.
    [Fact]
    public async Task ReadAsStreamAsync_PendingContentWithCancelledToken_ThrowsOperationCanceled()
    {
        // Arrange
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var content = new PendingContent(release.Task);

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => ReadAsStreamAsync(content, new CancellationToken(true)));
        release.SetResult(true);
    }

    private sealed class PendingContent(Task release) : HttpContent
    {
        protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context)
        {
            await release.ConfigureAwait(false);
            stream.WriteByte(1);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
#endif
}

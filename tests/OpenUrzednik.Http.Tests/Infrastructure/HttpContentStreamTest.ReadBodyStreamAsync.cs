using OpenUrzednik.Http.Infrastructure;

using Shouldly;

namespace OpenUrzednik.Http.Tests.Infrastructure;

public partial class HttpContentStreamTest
{
    [Fact]
    public async Task ReadBodyStreamAsync_Content_ReturnsItsBody()
    {
        // Arrange
        using var content = new ByteArrayContent([1, 2, 3]);
        using var copy = new MemoryStream();

        // Act
        using var stream = await content.ReadBodyStreamAsync(TestContext.Current.CancellationToken);

        // Assert
        await stream.CopyToAsync(copy, 81920, TestContext.Current.CancellationToken);
        copy.ToArray().ShouldBe([(byte)1, (byte)2, (byte)3]);
    }

    [Fact]
    public async Task ReadBodyStreamAsync_NullContent_ReturnsAnEmptyStreamOnNetStandardAndThrowsOnDotNet()
    {
        // Arrange
        // .NET Framework leaves HttpResponseMessage.Content null when there is no body; .NET always sets one. Calling the method
        // directly reaches the netstandard2.0 branch's null check on any runtime (the http-netstandard shard, ADR-0028).
        HttpContent content = null!;
        Stream? stream = null;

        // Act
#pragma warning disable IDISP001, IDISP003 // The method returns Stream.Null (asserted below) or throws: nothing to dispose.
        var exception = await Record.ExceptionAsync(async () => stream = await content.ReadBodyStreamAsync(TestContext.Current.CancellationToken));
#pragma warning restore IDISP001, IDISP003

        // Assert
#if NET
        exception.ShouldBeOfType<NullReferenceException>();
#else
        exception.ShouldBeNull();
        stream.ShouldBeSameAs(Stream.Null);
#endif
    }
}

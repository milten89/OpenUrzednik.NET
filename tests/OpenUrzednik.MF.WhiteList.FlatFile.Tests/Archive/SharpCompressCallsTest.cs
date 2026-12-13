using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using SharpCompress.Common;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class SharpCompressCallsTest
{
    [Fact]
    public void Call_Returns_TheCallsResult()
    {
        // Act & Assert
        SharpCompressCalls.Call(20, static state => state + 1).ShouldBe(21);
    }

    [Theory]
    [InlineData(typeof(SharpCompressException))]
    [InlineData(typeof(InvalidFormatException))]
    [InlineData(typeof(IndexOutOfRangeException))]
    [InlineData(typeof(NotSupportedException))]
    [InlineData(typeof(NullReferenceException))]
    [InlineData(typeof(OverflowException))]
    [InlineData(typeof(ArgumentNullException))]
    public void Call_PinnedException_ThrowsArchiveReadException(Type type)
    {
        // Arrange
        var thrown = (Exception)Activator.CreateInstance(type, "damaged")!;

        // Act
        var exception = Should.Throw<ArchiveReadException>(() => SharpCompressCalls.Call(thrown, static Exception (e) => throw e));

        // Assert
        exception.InnerException.ShouldBeSameAs(thrown);
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(ArgumentOutOfRangeException))]
    [InlineData(typeof(IOException))]
    public void Call_OtherException_Propagates(Type type)
    {
        // Arrange
        var thrown = (Exception)Activator.CreateInstance(type, "other")!;

        // Act & Assert
        Should.Throw<Exception>(() => SharpCompressCalls.Call(thrown, static Exception (e) => throw e)).ShouldBeSameAs(thrown);
    }
}

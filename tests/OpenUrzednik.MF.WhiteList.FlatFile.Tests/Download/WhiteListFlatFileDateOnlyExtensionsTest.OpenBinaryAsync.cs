#if NET
using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDateOnlyExtensionsTest
{
    [Fact]
    public async Task OpenBinaryAsync_Date_CallsTheDateTimeMethodWithMidnight()
    {
        // Arrange
        var sut = CreateSut(out _);
        using var file = new MemoryStream(await BinaryFileAsync());

        // Act
        var result = await sut.OpenBinaryAsync(new DateOnly(2019, 11, 21), file, TestContext.Current.CancellationToken);

        // Assert
        using var day = result.Value;
        day.Date.ShouldBe(new DateTime(2019, 11, 21));
    }

    [Fact]
    public async Task OpenBinaryAsync_OtherDate_PassesIt()
    {
        // Arrange
        var sut = CreateSut(out _);
        using var file = new MemoryStream(await BinaryFileAsync());

        // Act
        var result = await sut.OpenBinaryAsync(new DateOnly(2019, 11, 20), file, TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDateMismatchError>().ExpectedDate.ShouldBe(new DateTime(2019, 11, 20));
    }

    [Fact]
    public async Task OpenBinaryAsync_Cancelled_PassesTheToken()
    {
        // Arrange
        var sut = CreateSut(out _);
        using var file = new MemoryStream(await BinaryFileAsync());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sut.OpenBinaryAsync(new DateOnly(2019, 11, 21), file, cts.Token));
    }

    [Fact]
    public void OpenBinaryAsync_NullClient_ThrowsArgumentNullException()
    {
        // Arrange
        using var stream = new MemoryStream();

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = ((WhiteListFlatFileDownloadClient)null!).OpenBinaryAsync(new DateOnly(2019, 11, 21), stream); })
            .ParamName.ShouldBe("client");
    }
}
#endif

#if NET
using OpenUrzednik.Core.Errors;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDateOnlyExtensionsTest
{
    [Fact]
    public async Task DownloadAsync_Date_CallsTheDateTimeMethodWithMidnight()
    {
        // Arrange
        var sut = CreateSut(out var handler);

        // Act
        var result = await sut.DownloadAsync(new DateOnly(2019, 11, 20), TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<Transport.Http.HttpNotFoundError>();
        handler.Request!.RequestUri!.AbsolutePath.ShouldBe("/plikplaski/20191120.7z");
    }

    [Fact]
    public async Task DownloadAsync_DayAfterTomorrow_ReturnsTheValidationErrorWithMidnight()
    {
        // Arrange
        var sut = CreateSut(out _);

        // Act
        var result = await sut.DownloadAsync(new DateOnly(2019, 11, 23), TestContext.Current.CancellationToken);

        // Assert
        var value = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ValidationError<DateTime>>().Value;
        value.ShouldBe(new DateTime(2019, 11, 23));
        value.Kind.ShouldBe(DateTimeKind.Unspecified);
    }

    [Fact]
    public async Task DownloadAsync_Cancelled_PassesTheToken()
    {
        // Arrange
        var sut = CreateSut(out _);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sut.DownloadAsync(new DateOnly(2019, 11, 20), cts.Token));
    }

    [Fact]
    public void DownloadAsync_NullClient_ThrowsArgumentNullException()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = ((WhiteListFlatFileDownloadClient)null!).DownloadAsync(new DateOnly(2019, 11, 20)); })
            .ParamName.ShouldBe("client");
    }
}
#endif

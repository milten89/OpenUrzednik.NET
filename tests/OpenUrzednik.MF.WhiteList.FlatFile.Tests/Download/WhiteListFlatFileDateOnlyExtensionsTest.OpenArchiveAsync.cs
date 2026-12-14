#if NET
using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDateOnlyExtensionsTest
{
    [Fact]
    public async Task OpenArchiveAsync_Date_CallsTheDateTimeMethodWithMidnight()
    {
        // Arrange
        var sut = CreateSut(out _);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await sut.OpenArchiveAsync(new DateOnly(2019, 11, 21), archive, TestContext.Current.CancellationToken);

        // Assert
        using var day = result.Value;
        day.Date.ShouldBe(new DateTime(2019, 11, 21));
    }

    [Fact]
    public async Task OpenArchiveAsync_OtherDate_PassesIt()
    {
        // Arrange
        var sut = CreateSut(out _);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await sut.OpenArchiveAsync(new DateOnly(2019, 11, 20), archive, TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDateMismatchError>().ExpectedDate.ShouldBe(new DateTime(2019, 11, 20));
    }

    [Fact]
    public async Task OpenArchiveAsync_Cancelled_PassesTheToken()
    {
        // Arrange
        var sut = CreateSut(out _);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sut.OpenArchiveAsync(new DateOnly(2019, 11, 21), archive, cts.Token));
    }

    [Fact]
    public void OpenArchiveAsync_NullClient_ThrowsArgumentNullException()
    {
        // Arrange
        using var stream = new MemoryStream();

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = ((WhiteListFlatFileDownloadClient)null!).OpenArchiveAsync(new DateOnly(2019, 11, 21), stream); })
            .ParamName.ShouldBe("client");
    }
}
#endif

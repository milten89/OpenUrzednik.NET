using Microsoft.Extensions.Time.Testing;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;

public sealed partial class WhiteListFlatFileRefresherTest
{
    private static FakeTimeProvider Clock => new(Now);

    [Fact]
    public void Constructor_NullDownloadClient_ThrowsArgumentNullException()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new WhiteListFlatFileRefresher(null!, _hot, _cold, timeProvider: Clock)).ParamName.ShouldBe("downloadClient");
    }

    [Fact]
    public void Constructor_NullStore_ThrowsArgumentNullException()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new WhiteListFlatFileRefresher(Client(), null!, _cold, timeProvider: Clock)).ParamName.ShouldBe("store");
    }

    [Fact]
    public void Constructor_NullArchiveStoreWithTheColdCacheOn_ThrowsArgumentNullException()
    {
        // Act & Assert
#pragma warning disable MA0167 // The short constructor, which takes no clock, is what this line checks.
        Should.Throw<ArgumentNullException>(() => new WhiteListFlatFileRefresher(Client(), _hot, null!)).ParamName.ShouldBe("archiveStore");
#pragma warning restore MA0167
        Should.Throw<ArgumentNullException>(() => new WhiteListFlatFileRefresher(Client(), _hot, null, options: new WhiteListFlatFileOptions { ColdCacheMaxFiles = 1 }, timeProvider: Clock))
            .ParamName.ShouldBe("archiveStore");
    }

    [Fact]
    public void Constructor_NullArchiveStoreWithTheColdCacheOff_DoesNotThrow()
    {
        // Act & Assert
        Should.NotThrow(() => new WhiteListFlatFileRefresher(Client(), _hot, null, options: new WhiteListFlatFileOptions { ColdCacheMaxFiles = 0 }, timeProvider: Clock));
    }

    [Fact]
    public void Constructor_MinistryStoreIsTheColdCache_ThrowsArgumentException()
    {
        // Act & Assert
        Should.Throw<ArgumentException>(() => new WhiteListFlatFileRefresher(Client(), _hot, _cold, ministryArchiveStore: _cold, timeProvider: Clock))
            .ParamName.ShouldBe("ministryArchiveStore");
    }

    [Fact]
    public void Constructor_InvalidOptions_ThrowsArgumentException()
    {
        // Act & Assert
        Should.Throw<ArgumentException>(() => new WhiteListFlatFileRefresher(Client(), _hot, _cold, options: new WhiteListFlatFileOptions { HotCacheMaxDays = 0 }, timeProvider: Clock))
            .ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.HotCacheMaxDays));
    }

    [Fact]
    public async Task Constructor_ShortForm_UsesTheBinaryFormatAndTheDefaults()
    {
        // Arrange
#pragma warning disable MA0167 // The short constructor, which takes no clock, is what this test checks.
        var sut = new WhiteListFlatFileRefresher(Client(), _hot, _cold);
#pragma warning restore MA0167

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result);
        _cold[Day].ShouldBe(await BinaryFileAsync());
    }

}

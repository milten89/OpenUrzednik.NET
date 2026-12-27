using System.Runtime.InteropServices;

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

    // Two disk archive stores in directories under one root; the constructor reads only the paths, so none of them is created.
    private static (WhiteListFlatFileDiskArchiveStore ColdCache, WhiteListFlatFileDiskArchiveStore Ministry) DiskArchiveStores(string coldCache, string ministry)
    {
        var root = Path.Join(Path.GetTempPath(), "OpenUrzednik.Tests.Refresh");
        return (new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = Path.Join(root, coldCache) }),
            new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = Path.Join(root, ministry) }));
    }

    [Theory]
    [InlineData("cold")]
    [InlineData("cold/")]
    [InlineData("originals/../cold")]
    public void Constructor_DiskArchiveStoresOfOneDirectory_ThrowArgumentException(string ministry)
    {
        // Arrange: the same directory, also with a trailing separator or through another folder.
        var (coldCache, ministryStore) = DiskArchiveStores("cold", ministry);

        // Act & Assert
        Should.Throw<ArgumentException>(() => new WhiteListFlatFileRefresher(Client(), _hot, coldCache, ministryArchiveStore: ministryStore, timeProvider: Clock))
            .ParamName.ShouldBe("ministryArchiveStore");
    }

    [Fact]
    public void Constructor_TwoDefaultDiskArchiveStores_ThrowArgumentException()
    {
        // Act & Assert: both use the cold cache's default directory.
        Should.Throw<ArgumentException>(() => new WhiteListFlatFileRefresher(Client(), _hot, new WhiteListFlatFileDiskArchiveStore(),
            ministryArchiveStore: new WhiteListFlatFileDiskArchiveStore(), timeProvider: Clock)).ParamName.ShouldBe("ministryArchiveStore");
    }

    [Theory]
    [InlineData("originals")]
    [InlineData("cold2")]
    [InlineData("cold/originals")]
    public void Constructor_DiskArchiveStoresOfTheirOwnDirectories_DoesNotThrow(string ministry)
    {
        // Arrange
        var (coldCache, ministryStore) = DiskArchiveStores("cold", ministry);

        // Act & Assert
        Should.NotThrow(() => new WhiteListFlatFileRefresher(Client(), _hot, coldCache, ministryArchiveStore: ministryStore, timeProvider: Clock));
    }

    [Fact]
    public void Constructor_DiskArchiveStoresOfOneDirectoryInAnotherCase_ThrowOnlyOnWindows()
    {
        // Arrange: Windows paths ignore case; other systems' don't by default.
        var (coldCache, ministryStore) = DiskArchiveStores("cold", "COLD");

        // Act
        var created = Record.Exception(() => new WhiteListFlatFileRefresher(Client(), _hot, coldCache, ministryArchiveStore: ministryStore, timeProvider: Clock));

        // Assert
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            created.ShouldBeOfType<ArgumentException>().ParamName.ShouldBe("ministryArchiveStore");
        else
            created.ShouldBeNull();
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
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Download);
        _cold[Day].ShouldBe(await BinaryFileAsync());
    }

}

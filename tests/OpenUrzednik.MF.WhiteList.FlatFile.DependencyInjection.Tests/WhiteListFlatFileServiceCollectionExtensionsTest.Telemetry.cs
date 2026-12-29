using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.TestCommon;

using Polly.Timeout;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

// Each component the package builds logs through the registered ILoggerFactory, under its own full type name.
public sealed partial class WhiteListFlatFileServiceCollectionExtensionsTest
{
    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFile_LoggingRegistered_VerifierLogsUnderItsTypeName()
    {
        // Arrange
        using var loggerProvider = new RecordingLoggerProvider();
        using var provider = BuildProvider(configureServices: services => services.AddLogging(logging => logging.AddProvider(loggerProvider)));

        // Act: the store has no day yet.
        await provider.GetRequiredService<IWhiteListFlatFileVerifier>().CheckNipAsync(Nip, Day, Token);

        // Assert
        loggerProvider.Entries.ShouldContain(entry =>
            entry.Category == "OpenUrzednik.MF.WhiteList.FlatFile.WhiteListFlatFileVerifier" && entry.EventId.Id == WhiteListFlatFileLogEvents.DayNotFound);
    }

    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFile_LoggingRegistered_DownloadClientLogsUnderItsTypeName()
    {
        // Arrange
        using var loggerProvider = new RecordingLoggerProvider();
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        services.AddLogging(logging => logging.AddProvider(loggerProvider));
        services.AddOpenUrzednikMFWhiteListFlatFile(options => options.WorkDirectory = WorkDirectory)
            .ConfigurePrimaryHttpMessageHandler(() => new DelegatingStubHttpMessageHandler((_, _) => throw new TimeoutRejectedException()));
        using var provider = services.BuildServiceProvider();

        // Act
        await provider.GetRequiredService<WhiteListFlatFileDownloadClient>().DownloadAsync(Day, Token);

        // Assert
        loggerProvider.Entries.ShouldContain(entry =>
            entry.Category == "OpenUrzednik.MF.WhiteList.FlatFile.WhiteListFlatFileDownloadClient" && entry.EventId.Id == WhiteListFlatFileLogEvents.RequestTimedOut);
    }

    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFile_LoggingRegistered_RefresherLogsUnderItsTypeName()
    {
        // Arrange: a refresh kept the day's binary archive, which then lost a byte.
        using (var first = BuildProvider())
            await RefreshAsync(first);
        var path = Path.Join(_root.File("cold"), "20191121.archive");
        var damaged = await File.ReadAllBytesAsync(path, Token);
        damaged[damaged.Length / 2] ^= 0xFF;
        await File.WriteAllBytesAsync(path, damaged, Token);
        Directory.Delete(_root.File("hot"), recursive: true);
        using var loggerProvider = new RecordingLoggerProvider();
        using var provider = BuildProvider(configureServices: services => services.AddLogging(logging => logging.AddProvider(loggerProvider)));

        // Act
        await RefreshAsync(provider);

        // Assert
        loggerProvider.Entries.ShouldContain(entry =>
            entry.Category == "OpenUrzednik.MF.WhiteList.FlatFile.WhiteListFlatFileRefresher" && entry.EventId.Id == WhiteListFlatFileLogEvents.ArchiveDamaged);
    }

    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFile_LoggingRegistered_DiskStoreLogsUnderItsTypeName()
    {
        // Arrange: a refresh stored the day, whose header then lost a byte.
        using (var first = BuildProvider())
            await RefreshAsync(first);
        var path = Path.Join(_root.File("hot"), "20191121.bin");
        var damaged = await File.ReadAllBytesAsync(path, Token);
        damaged[0] ^= 0xFF;
        await File.WriteAllBytesAsync(path, damaged, Token);
        using var loggerProvider = new RecordingLoggerProvider();
        using var provider = BuildProvider(configureServices: services => services.AddLogging(logging => logging.AddProvider(loggerProvider)));

        // Act
        await provider.GetRequiredService<IWhiteListFlatFileVerifier>().CheckNipBankAccountAsync(Nip, Account, Day, Token);

        // Assert
        loggerProvider.Entries.ShouldContain(entry =>
            entry.Category == "OpenUrzednik.MF.WhiteList.FlatFile.WhiteListFlatFileDiskStore" && entry.EventId.Id == WhiteListFlatFileLogEvents.StoredDayDamaged);
    }
}

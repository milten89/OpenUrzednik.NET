using System.Net;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

// Shared helpers; tests are in one file per method. A test that runs the real flat file keeps its stores and work directory in its own
// temporary folder, and the stub primary handler answers the fixture's day with the ministry's test day (the flat-file tests' valid.7z
// fixture) and every other day with 404.
public sealed partial class WhiteListFlatFileHostingServiceCollectionExtensionsTest : IDisposable
{
    // The fixture's pair of the ministry's test day, on the exempt list (tests/OpenUrzednik.MF.WhiteList.FlatFile.Tests/MinistryTestPairs.cs).
    private const string Nip = "1120000411";
    private const string Account = "33144010558221640315760086";

    // 12:00 on 2019-11-21 in Warsaw (CET): "today" is the fixture's day.
    private static readonly DateTimeOffset Noon = new(2019, 11, 21, 11, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Day = new(2019, 11, 21);

    private static readonly byte[] Archive = ReadArchive();

    private readonly TempDirectory _root = new();

    public void Dispose() => _root.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The default setup at noon, with the scripted refresher and a store of the test's own.
    private static ServiceProvider BuildScripted(ScriptedRefresher refresher, IWhiteListFlatFileStore store)
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new TimerRecordingTimeProvider(Noon));
        services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh();
        services.AddSingleton<IWhiteListFlatFileRefresher>(refresher);
        services.AddSingleton(store);
        return services.BuildServiceProvider();
    }

    // The flat file on the built-in disk stores in the test's folder, with the fixture as the 2019-11-21 download.
    private IHttpClientBuilder OnTestFolders(IHttpClientBuilder builder)
        => builder.ConfigurePrimaryHttpMessageHandler(ArchiveHandler)
            .UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileDiskStore, WhiteListFlatFileDiskStoreOptions>(options => options.Directory = _root.File("hot"))
            .UseOpenUrzednikMFWhiteListFlatFileArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>(
                options => options.Directory = _root.File("cold"));

    private static DelegatingStubHttpMessageHandler ArchiveHandler()
        => new((request, _) => Task.FromResult(request.RequestUri!.AbsolutePath.EndsWith("/20191121.7z", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Archive) }
            : new HttpResponseMessage(HttpStatusCode.NotFound)));

    // The daily refresh of the only setup registered: its repair starts before it, and there is no other hosted service.
    private static WhiteListFlatFileDailyRefreshService SingleDailyRefresh(IServiceProvider provider)
    {
        var services = provider.GetServices<IHostedService>().ToList();
        services.Count.ShouldBe(2);
        services[0].ShouldBeOfType<WhiteListFlatFileRepairService>();
        return services[1].ShouldBeOfType<WhiteListFlatFileDailyRefreshService>();
    }

    private static WhiteListFlatFileRepairService RepairOf(IServiceProvider provider)
        => provider.GetServices<IHostedService>().OfType<WhiteListFlatFileRepairService>().ShouldHaveSingleItem();

    private static Task<T> TakeAsync<T>(Signals<T> queue, BackgroundService service)
        => ServiceSteps.TakeAsync(queue, service.ExecuteTask ?? throw new InvalidOperationException("The service hasn't started."));

    // Changes one byte of the header of the only stored day's file, which its opening checks.
    private void DamageTheHotDay()
    {
        var path = Directory.GetFiles(_root.File("hot"), "*.bin").ShouldHaveSingleItem();
        using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        file.Position = 16;
        var value = file.ReadByte();
        file.Position = 16;
        file.WriteByte((byte)(value ^ 0xFF));
    }

    private static byte[] ReadArchive()
    {
        using var stream = typeof(WhiteListFlatFileHostingServiceCollectionExtensionsTest).Assembly.GetManifestResourceStream("valid.7z")
            ?? throw new InvalidOperationException("The valid.7z fixture isn't embedded.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>
    /// A logger provider that hands each entry of one service's category, the daily refresh's by default, to the test as it is written.
    /// </summary>
    private sealed class SignallingLoggerProvider(string service = "WhiteListFlatFileDailyRefreshService") : ILoggerProvider
    {
        private readonly string _category = "OpenUrzednik.MF.WhiteList.FlatFile.Hosting." + service;

        public Signals<LogEntry> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

        public void Dispose()
        {
            // Nothing to release.
        }

        private sealed class Logger(SignallingLoggerProvider provider, string category) : ILogger
        {
            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (string.Equals(category, provider._category, StringComparison.Ordinal))
                    provider.Entries.Add(new LogEntry(category, logLevel, eventId, formatter(state, exception)));
            }

            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull
                => null;
        }
    }
}

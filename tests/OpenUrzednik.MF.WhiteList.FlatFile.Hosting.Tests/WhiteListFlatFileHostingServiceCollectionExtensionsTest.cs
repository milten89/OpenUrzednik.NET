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

    private static IHostedService SingleHostedService(IServiceProvider provider)
    {
        var service = provider.GetServices<IHostedService>().ShouldHaveSingleItem();
        service.ShouldBeOfType<WhiteListFlatFileDailyRefreshService>();
        return service;
    }

    // The next item of the queue, or the service's own exception when it ends first.
    private static async Task<T> TakeAsync<T>(SignalQueue<T> queue, IHostedService service)
    {
        var take = queue.TakeAsync();
        var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = Token.Register(() => cancelled.TrySetCanceled(Token));
        var executeTask = ((BackgroundService)service).ExecuteTask ?? throw new InvalidOperationException("The service hasn't started.");
        var first = await Task.WhenAny(take, executeTask, cancelled.Task);
        if (first == take)
            return await take;

        await first;
        throw new InvalidOperationException("The service ended while the test waited for its next step.");
    }

    private static byte[] ReadArchive()
    {
        using var stream = typeof(WhiteListFlatFileHostingServiceCollectionExtensionsTest).Assembly.GetManifestResourceStream("valid.7z")
            ?? throw new InvalidOperationException("The valid.7z fixture isn't embedded.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>A logger provider that hands each entry of the daily refresh's category to the test as it is written.</summary>
    private sealed class SignallingLoggerProvider : ILoggerProvider
    {
        public const string Category = "OpenUrzednik.MF.WhiteList.FlatFile.Hosting.WhiteListFlatFileDailyRefreshService";

        public SignalQueue<LogEntry> Entries { get; } = new();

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
                if (string.Equals(category, Category, StringComparison.Ordinal))
                    provider.Entries.Add(new LogEntry(category, logLevel, eventId, formatter(state, exception)));
            }

            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull
                => null;
        }
    }
}

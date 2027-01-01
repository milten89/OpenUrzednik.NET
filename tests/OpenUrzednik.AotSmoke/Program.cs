// Native AOT smoke test (#118): runs the published libraries as native code, offline. A stub handler answers with bodies
// captured from the real NBP and MF White List APIs; each check prints PASS or FAIL, and any failure makes the exit code 1.
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Reflection;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Diagnostics;
using OpenUrzednik.Extensions.Logging;
using OpenUrzednik.MF.WhiteList;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.Nbp;
using OpenUrzednik.Transport.Http;

using static System.FormattableString;

[assembly: SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high", Scope = "member", Target = "~M:Program.<Main>$(System.String[])", Justification = "The smoke app is one flat list of independent checks: each && in a check counts, so the score is the length of the file, not its nesting.")]

var failures = 0;

void Check(string name, bool ok, string detail = "")
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(ok || detail.Length == 0 ? "" : $": {detail}")}");
    if (!ok)
        failures++;
}

string Describe<T>(OpenUrzednikResult<T> result) =>
    result.IsSuccess ? $"value {result.Value}" : string.Join("; ", result.Errors.Select(e => $"{e.Code}: {e.Message}"));

// Spans: the shared OpenUrzednik.Nbp source must reach a listener.
var spans = new List<string>();
using var listener = new ActivityListener
{
    ShouldListenTo = source => source.Name == NbpTelemetry.SourceName,
    Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
    ActivityStopped = activity => { lock (spans) spans.Add(activity.OperationName); },
};
ActivitySource.AddActivityListener(listener);

// Metrics: the clients' operation durations on the shared OpenUrzednik.Nbp meter.
var operations = new List<string>();
using var nbpMeterListener = new System.Diagnostics.Metrics.MeterListener();
nbpMeterListener.InstrumentPublished = (instrument, l) => { if (instrument.Meter.Name == NbpTelemetry.SourceName) l.EnableMeasurementEvents(instrument); };
nbpMeterListener.SetMeasurementEventCallback<double>((instrument, _, tags, _) =>
{
    foreach (var tag in tags)
        if (tag.Key == "openurzednik.operation")
            lock (operations) operations.Add($"{instrument.Name} {tag.Value}");
});
nbpMeterListener.Start();

// Logs: a provider that formats every entry and reads its structured state, so the logging path runs as native code too.
using var logs = new RecordingLoggerProvider();
using var loggerFactory = LoggerFactory.Create(logging => logging.AddProvider(logs).SetMinimumLevel(LogLevel.Debug));

// 1. The clients without DI, with the logging and tracing adapters.
using (var httpClient = new HttpClient(new FixtureHandler()))
{
    var gold = new NbpGoldPriceClient(httpClient, null, null, new OpenUrzednikTelemetry
    {
        Logger = loggerFactory.CreateOpenUrzednikLogger<NbpGoldPriceClient>(),
        TraceSource = ActivityTraceSource.GetShared(NbpTelemetry.SourceName),
        Metrics = MeterMetrics.GetShared(NbpTelemetry.SourceName),
    });
    var goldLatest = await gold.GetLatestAsync();
    Check("gold: latest price", goldLatest.IsSuccess && goldLatest.Value.Price == 517.55m, Describe(goldLatest));

    var rates = new NbpCurrencyExchangeRateClient(httpClient, null, null,
        new OpenUrzednikTelemetry { Logger = loggerFactory.CreateOpenUrzednikLogger<NbpCurrencyExchangeRateClient>() });
    var usd = await rates.GetLatestAsync("USD");
    Check("currency: USD mid rate", usd.IsSuccess && usd.Value.Rates[0].Price == 3.8762m, Describe(usd));
    var usdBuySell = await rates.GetBuySellLatestAsync("USD");
    Check("currency: USD bid/ask", usdBuySell.IsSuccess && usdBuySell.Value.Rates[0].Ask == 3.9115m, Describe(usdBuySell));

    var tables = new NbpExchangeRateTableClient(httpClient);
    var tableA = await tables.GetLatestAsync(TableType.A);
    Check("table: A has USD", tableA.IsSuccess && tableA.Value.Rates.Any(r => r.CurrencyCode == "USD"), Describe(tableA));
    var tableC = await tables.GetBuySellLatestAsync();
    Check("table: C has USD", tableC.IsSuccess && tableC.Value.Rates.Any(r => r.CurrencyCode == "USD"), Describe(tableC));

    var invalid = await rates.GetTopCountAsync("USD", 0);
    Check("validation: returned as ValidationError", invalid.IsFailure && invalid.Errors[0] is ValidationError, Describe(invalid));
    Check("validation: a top count is ValidationError<int> with its value in Metadata",
        invalid.IsFailure && invalid.Errors[0] is ValidationError<int> { Value: 0 } && Equals(invalid.Errors[0].Metadata[ValidationError.ValueMetadataKey], 0), Describe(invalid));
    var reversed = await new NbpGoldPriceClient(httpClient).GetAsync(new DateTime(2026, 2, 2), new DateTime(2026, 1, 5));
    Check("validation: a reversed range is RangeValidationError<DateTime> with ISO 8601 bounds in Metadata",
        reversed.IsFailure && reversed.Errors[0] is RangeValidationError<DateTime> { StartName: "from", EndName: "to" }
            && Equals(reversed.Errors[0].Metadata[RangeValidationError.StartMetadataKey], "2026-02-02") && Equals(reversed.Errors[0].Metadata[RangeValidationError.EndMetadataKey], "2026-01-05"), Describe(reversed));
    Check("logging: entries with an event id, a message and structured state",
        logs.Entries.Any(e => e.EventId.Id != 0 && e.Message.Length > 0 && e.StateKeys.Contains("{OriginalFormat}")),
        string.Join("; ", logs.Entries.Select(e => $"{e.EventId} {e.Message}")));
}

// 2. Error paths: a 404 and a body that isn't JSON.
using (var httpClient = new HttpClient(new FixtureHandler(HttpStatusCode.NotFound, "error-404.txt")))
{
    var notFound = await new NbpGoldPriceClient(httpClient).GetLatestAsync();
    Check("error: 404 is NotFoundError with the status code",
        notFound.IsFailure && notFound.Errors[0] is NotFoundError && notFound.Errors[0].GetHttpStatus() == HttpStatusCode.NotFound, Describe(notFound));
    Check("error: 404 is HttpNotFoundError with IOpenUrzednikHttpStatusCode",
        notFound.IsFailure && notFound.Errors[0] is HttpNotFoundError { StatusCode: HttpStatusCode.NotFound } && notFound.Errors[0] is IOpenUrzednikHttpStatusCode { StatusCode: HttpStatusCode.NotFound }, Describe(notFound));
    try
    {
        notFound.EnsureSuccess();
        Check("error: EnsureSuccess throws NotFoundException", false, "no exception");
    }
    catch (NotFoundException)
    {
        Check("error: EnsureSuccess throws NotFoundException", true);
    }
}

using (var httpClient = new HttpClient(new FixtureHandler(HttpStatusCode.OK, body: "{ not json")))
{
    var malformed = await new NbpGoldPriceClient(httpClient).GetLatestAsync();
    Check("error: malformed JSON is a serialization error",
        malformed.IsFailure && malformed.Errors[0].Code == SerializationError.ErrorCode, Describe(malformed));
}

// Metadata forms under Native AOT: ISO 8601 durations from Core's formatter, the HTTP status as an int (ADR-0031).
var rateLimited = new HttpRateLimitExceededError("Too many requests.", TimeSpan.FromSeconds(90), HttpStatusCode.TooManyRequests);
var timedOut = new RequestTimeoutError("Timed out.", TimeSpan.FromMilliseconds(500));
Check("metadata: durations are ISO 8601 and the HTTP status an int",
    Equals(rateLimited.Metadata[RateLimitExceededError.RetryAfterDurationMetadataKey], "PT1M30S") && Equals(rateLimited.Metadata[HttpStatusExtensions.StatusCodeMetadataKey], 429)
        && Equals(timedOut.Metadata[RequestTimeoutError.TimeoutMetadataKey], "PT0.5S"),
    $"{rateLimited.Metadata[RateLimitExceededError.RetryAfterDurationMetadataKey]} {rateLimited.Metadata[HttpStatusExtensions.StatusCodeMetadataKey]} {timedOut.Metadata[RequestTimeoutError.TimeoutMetadataKey]}");

// MF White List (ADR-0032): its public error types built directly and read as an app would, through the provider's detail interface,
// the HTTP status accessor and Metadata; then the client's searches, offline.
var whiteListBadRequest = new WhiteListBadRequestError("MF White List API rejected the request: WL-115 Invalid NIP.", HttpStatusCode.BadRequest, "WL-115");
Check("mf white list: a 400 with WL-115 is WhiteListBadRequestError with its code and status",
    whiteListBadRequest is BadRequestError and IWhiteListErrorCode { WhiteListCode: "WL-115" }
        && whiteListBadRequest.GetHttpStatus() == HttpStatusCode.BadRequest
        && Equals(whiteListBadRequest.Metadata[WhiteListErrorMetadata.WhiteListCodeMetadataKey], "WL-115")
        && Equals(whiteListBadRequest.Metadata[HttpStatusExtensions.StatusCodeMetadataKey], 400),
    $"{whiteListBadRequest.Metadata[WhiteListErrorMetadata.WhiteListCodeMetadataKey]} {whiteListBadRequest.Metadata[HttpStatusExtensions.StatusCodeMetadataKey]}");
var whiteListNotFound = new WhiteListNotFoundError("Not on the list.", "Ab12c-3d4ef5g", new DateTimeOffset(2026, 11, 8, 14, 5, 9, TimeSpan.FromHours(1)));
Check("mf white list: the proof of a check is in Metadata, the time as ISO 8601 with the offset",
    whiteListNotFound is NotFoundError
        && Equals(whiteListNotFound.Metadata[WhiteListNotFoundError.RequestIdMetadataKey], "Ab12c-3d4ef5g")
        && Equals(whiteListNotFound.Metadata[WhiteListNotFoundError.RequestDateTimeMetadataKey], "2026-11-08T14:05:09+01:00"),
    $"{whiteListNotFound.Metadata[WhiteListNotFoundError.RequestDateTimeMetadataKey]}");

// The White List client offline, with answers captured from the API: both result types and a subject that isn't on the list.
// Yesterday by the system clock, which the clients below check dates against (no TimeProvider given).
var whiteListDate = TimeProvider.System.GetLocalNow().Date.AddDays(-1);
using (var httpClient = new HttpClient(new FixtureHandler()))
{
    var whiteList = new WhiteListClient(httpClient);
    var byNip = await whiteList.SearchByNipAsync("3245174504", whiteListDate);
    var byNipSubjectMatches = byNip.IsSuccess && byNip.Value.Subject.Name == "Nazwa Firmy 1" && byNip.Value.Subject.VatStatus == VatStatus.Active;
    var byNipProofMatches = byNip.IsSuccess && byNip.Value.RequestId == "EftiD-99alll1" && byNip.Value.RequestDateTime.Offset == TimeSpan.FromHours(1);
    Check("mf white list: a NIP search maps the subject and the proof", byNipSubjectMatches && byNipProofMatches, Describe(byNip));
    var byAccount = await whiteList.SearchByBankAccountAsync("10101010100038252231000000", whiteListDate);
    Check("mf white list: an account search maps the subjects and the proof",
        byAccount.IsSuccess && byAccount.Value.Subjects is [{ Nip: "5260250274", HasVirtualAccounts: true }] && byAccount.Value.RequestId == "R43vM-99alln9",
        Describe(byAccount));
    var byNips = await whiteList.SearchByNipsAsync(["3245174504", "5260250274", "7368125416", "3245174504"], whiteListDate);
    Check("mf white list: a batch search maps each entry, its subjects or its error, and the proof",
        byNips.IsSuccess && byNips.Value.RequestId == "r5wrK-99b0ck2"
            && byNips.Value.Entries is [{ IsSuccess: true, Subjects: [{ Name: "Nazwa Firmy 1" }] }, { Error: WhiteListNotFoundError { RequestId: "r5wrK-99b0ck2" } }, { Error: WhiteListQueryRejectedError { WhiteListCode: "WL-115" } }, { IsSuccess: true }],
        Describe(byNips));
}

using (var httpClient = new HttpClient(new FixtureHandler(HttpStatusCode.OK, "wl-search-nip-not-found.json")))
{
    var notOnList = await new WhiteListClient(httpClient).SearchByRegonAsync("000002217", whiteListDate);
    Check("mf white list: a subject not on the list is WhiteListNotFoundError with the proof",
        notOnList.IsFailure && notOnList.Errors[0] is WhiteListNotFoundError { RequestId: "rd9zq-99alll1" } notFound
            && Equals(notFound.Metadata[WhiteListNotFoundError.RequestDateTimeMetadataKey], "2026-11-20T22:44:25+01:00"),
        Describe(notOnList));
}

using (var httpClient = new HttpClient(new FixtureHandler()))
{
    var assigned = await new WhiteListClient(httpClient).CheckNipBankAccountAsync("5260250274", "59101010100075912222000000", whiteListDate);
    Check("mf white list: a check answering TAK maps to true with the proof",
        assigned.IsSuccess && assigned.Value == new AccountCheckResult(true, "PxqUV-99b2nhh", new DateTimeOffset(2026, 11, 21, 18, 14, 17, TimeSpan.FromHours(1))),
        Describe(assigned));
}

using (var httpClient = new HttpClient(new FixtureHandler(HttpStatusCode.OK, "wl-check-nip-not-assigned.json")))
{
    var notAssigned = await new WhiteListClient(httpClient).CheckNipBankAccountAsync("3245174504", "61109010140000071219812874", whiteListDate);
    Check("mf white list: a check answering NIE maps to false with the proof",
        notAssigned.IsSuccess && notAssigned.Value is { AccountAssigned: false, RequestId: "wAaOW-99b2nhg" },
        Describe(notAssigned));
}

using (var httpClient = new HttpClient(new FixtureHandler(HttpStatusCode.OK, "wl-status-nip-active.json")))
{
    var status = await new WhiteListStatusClient(httpClient).GetVatStatusByNipAsync("1476620167", whiteListDate);
    Check("mf white list: a WL2 status C maps to Active with the day and the proof",
        status.IsSuccess && status.Value == new VatStatusResult(VatStatus.Active, new DateTime(2026, 11, 2), "Oytfp-99b3aea", new DateTimeOffset(2026, 11, 21, 19, 58, 34, TimeSpan.FromHours(1))),
        Describe(status));
}

using (var httpClient = new HttpClient(new FixtureHandler(HttpStatusCode.OK, "wl-status-nip-not-on-list.json")))
{
    var notInRegister = await new WhiteListStatusClient(httpClient).GetVatStatusByNipAsync("0074370710", whiteListDate);
    Check("mf white list: a WL2 status B is WhiteListNotFoundError with the proof",
        notInRegister.IsFailure && notInRegister.Errors[0] is WhiteListNotFoundError { RequestId: "MdAhc-99b3aea" },
        Describe(notInRegister));
}

// The White List flat file offline: a 7z archive built from the ministry's test JSON, downloaded and decoded as native code
// (SharpCompress, ADR-0024), one hash read back, and a 404 of today as "not published yet".
var flatFileWork = Path.Join(Path.GetTempPath(), "oun-aot-flat-file-" + Guid.NewGuid().ToString("N"));
try
{
    using (var httpClient = new HttpClient(new FixtureHandler()))
    {
        var flatFile = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = flatFileWork });
        var downloaded = await flatFile.DownloadAsync(new DateTime(2019, 11, 21));
        var firstHash = new byte[WhiteListFlatFileHash.Size];
        var read = 0;
        if (downloaded.IsSuccess)
        {
            using var day = downloaded.Value;
            using var reader = day.OpenActive();
            var hashes = new WhiteListFlatFileHash[1];
            read = await reader.ReadAsync(hashes);
            hashes[0].CopyTo(firstHash);
        }

        Check("mf white list flat file: a 7z archive decodes into a day whose first active hash is the test JSON's",
            downloaded.IsSuccess && downloaded.Value is { ActiveCount: 15, ExemptCount: 2, TransformationCount: 5000 } && read == 1
                && string.Equals(Convert.ToHexString(firstHash), "3ee8177a981d52827acf78c649a3328bbdb3aaabf705ac5aece11507f8f7b3e32ef5eae38cd9d08cb53cdf6f72707920910cf454ca0b8466245367af880cdf52", StringComparison.OrdinalIgnoreCase),
            Describe(downloaded));
    }

    using (var httpClient = new HttpClient(new FixtureHandler(HttpStatusCode.NotFound, body: "")))
    {
        // Tomorrow by UTC is always today or tomorrow in Warsaw, whatever the runner's time zone: a day not published yet.
        var unpublishedDay = TimeProvider.System.GetUtcNow().UtcDateTime.Date.AddDays(1);
        var notPublished = await new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = flatFileWork })
            .DownloadAsync(unpublishedDay);
        Check("mf white list flat file: a 404 of a day not published yet is WhiteListFlatFileNotPublishedError with the day in Metadata",
            notPublished.IsFailure && notPublished.Errors[0] is WhiteListFlatFileNotPublishedError { StatusCode: HttpStatusCode.NotFound } error
                && Equals(error.Metadata[WhiteListFlatFileNotPublishedError.DateMetadataKey], unpublishedDay.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)),
            Describe(notPublished));
    }

    // Both hot stores import the test day and answer a check of one of the ministry's test pairs through the verifier: the mapped
    // lookup's pointer code and the SHA-512 chain as native code.
    using (var httpClient = new HttpClient(new FixtureHandler()))
    {
        var flatFile = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = flatFileWork });
        using var diskStore = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = Path.Join(flatFileWork, "hot") });
        IWhiteListFlatFileStore[] stores = [diskStore, new WhiteListFlatFileMemoryStore()];
        foreach (var store in stores)
        {
            var downloaded = await flatFile.DownloadAsync(new DateTime(2019, 11, 21));
            OpenUrzednikResult? imported = null;
            if (downloaded.IsSuccess)
            {
                using var day = downloaded.Value;
                imported = await store.ImportAsync(day);
            }

            var checkedPair = await new WhiteListFlatFileVerifier(store).CheckNipBankAccountAsync("1120000411", "33144010558221640315760086", new DateTime(2019, 11, 21));
            Check($"mf white list flat file: {store.GetType().Name} imports the test day and the verifier finds a test pair exempt",
                imported is { IsSuccess: true } && checkedPair.IsSuccess && checkedPair.Value is { VatStatus: VatStatus.Exempt, VirtualAccount: false },
                Describe(checkedPair));
        }
    }
}
finally
{
    if (Directory.Exists(flatFileWork))
        Directory.Delete(flatFileWork, recursive: true);
}

// 3. Dependency injection: the default and a keyed registration, with logging.
var services = new ServiceCollection();
services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Debug));
services.AddOpenUrzednikNbp().ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler());
services.AddKeyedOpenUrzednikNbp("gateway", options => options.ApiUrl = "https://gateway.example.com/nbp/")
    .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler());
using (var provider = services.BuildServiceProvider())
{
    var diGold = await provider.GetRequiredService<INbpGoldPriceClient>().GetLatestAsync();
    Check("di: default client", diGold.IsSuccess, Describe(diGold));
    var keyedRates = await provider.GetRequiredKeyedService<INbpCurrencyExchangeRateClient>("gateway").GetLatestAsync("USD");
    Check("di: keyed client", keyedRates.IsSuccess, Describe(keyedRates));
}

// The same for the MF White List clients: the default registration (both clients) and a keyed one.
var whiteListServices = new ServiceCollection();
whiteListServices.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Debug));
whiteListServices.AddOpenUrzednikMFWhiteList().ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler());
whiteListServices.AddKeyedOpenUrzednikMFWhiteList("gateway", options => options.ApiUrl = "https://gateway.example.com/")
    .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler());
using (var provider = whiteListServices.BuildServiceProvider())
{
    var diSearch = await provider.GetRequiredService<IWhiteListClient>().SearchByNipAsync("3245174504", whiteListDate);
    Check("di: mf white list default search client", diSearch.IsSuccess, Describe(diSearch));
    var diStatus = await provider.GetRequiredService<IWhiteListStatusClient>().GetVatStatusByNipAsync("1476620167", whiteListDate);
    Check("di: mf white list default status client", diStatus.IsSuccess, Describe(diStatus));
    var keyedSearch = await provider.GetRequiredKeyedService<IWhiteListClient>("gateway").SearchByNipAsync("3245174504", whiteListDate);
    Check("di: mf white list keyed client", keyedSearch.IsSuccess, Describe(keyedSearch));
}

// The same for the White List flat file: a default setup on the disk stores with the ministry's archive format (Use…ArchiveFormat),
// a ministry archive store (Use…MinistryArchiveStore) and a retention policy of the app's own (Use…RetentionPolicy), and a keyed one
// on the memory store, so ActivatorUtilities builds the format, the stores and the policy as native code.
var flatFileDiRoot = Path.Join(Path.GetTempPath(), "oun-aot-flat-file-di-" + Guid.NewGuid().ToString("N"));
try
{
    var flatFileServices = new ServiceCollection();
    flatFileServices.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Debug));
    var retentionCalls = new SmokeRetentionCalls();
    flatFileServices.AddSingleton(retentionCalls);
    flatFileServices.AddOpenUrzednikMFWhiteListFlatFile(options => options.WorkDirectory = Path.Join(flatFileDiRoot, "work"))
        .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler())
        .UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileDiskStore, WhiteListFlatFileDiskStoreOptions>(options => options.Directory = Path.Join(flatFileDiRoot, "hot"))
        .UseOpenUrzednikMFWhiteListFlatFileArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>(
            options => options.Directory = Path.Join(flatFileDiRoot, "cold"))
        .UseOpenUrzednikMFWhiteListFlatFileArchiveFormat<WhiteListFlatFileMinistryArchiveFormat>()
        .UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>(
            options => options.Directory = Path.Join(flatFileDiRoot, "originals"))
        .UseOpenUrzednikMFWhiteListFlatFileRetentionPolicy<SmokeRetentionPolicy>();
    flatFileServices.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant", options => options.WorkDirectory = Path.Join(flatFileDiRoot, "tenant-work"))
        .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler())
        .UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileMemoryStore>()
        .UseOpenUrzednikMFWhiteListFlatFileArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>(
            options => options.Directory = Path.Join(flatFileDiRoot, "tenant-cold"));
    using (var provider = flatFileServices.BuildServiceProvider())
    {
        foreach (var key in new[] { "", "tenant" })
        {
            var refresher = key.Length == 0 ? provider.GetRequiredService<IWhiteListFlatFileRefresher>() : provider.GetRequiredKeyedService<IWhiteListFlatFileRefresher>(key);
            var verifier = key.Length == 0 ? provider.GetRequiredService<IWhiteListFlatFileVerifier>() : provider.GetRequiredKeyedService<IWhiteListFlatFileVerifier>(key);
            var refreshed = await refresher.RefreshAsync(new DateTime(2019, 11, 21));
            var checkedPair = await verifier.CheckNipBankAccountAsync("1120000411", "33144010558221640315760086", new DateTime(2019, 11, 21));
            Check($"di: mf white list flat file {(key.Length == 0 ? "default" : "keyed")} setup refreshes the test day and finds a test pair exempt",
                refreshed.IsSuccess && checkedPair.IsSuccess && checkedPair.Value.VatStatus == VatStatus.Exempt, Describe(refreshed) + " " + Describe(checkedPair));
        }
    }

    // The ministry's archive format keeps the .7z itself: its signature starts the cold cache's file.
    var coldArchive = Path.Join(flatFileDiRoot, "cold", "20191121.archive");
    var signature = File.Exists(coldArchive) ? (await File.ReadAllBytesAsync(coldArchive)).Take(6).ToArray() : [];
    Check("di: mf white list flat file Use…ArchiveFormat keeps the ministry's archive in the cold cache",
        signature is [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C], Convert.ToHexString(signature));

    // The ministry archive store keeps the .7z of the download, and the default setup's refresh asked the app's own policy.
    var original = Path.Join(flatFileDiRoot, "originals", "20191121.archive");
    var originalSignature = File.Exists(original) ? (await File.ReadAllBytesAsync(original)).Take(6).ToArray() : [];
    Check("di: mf white list flat file Use…MinistryArchiveStore keeps the ministry's archive",
        originalSignature is [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C], Convert.ToHexString(originalSignature));
    Check("di: mf white list flat file Use…RetentionPolicy builds the app's policy and the refresh asks it",
        retentionCalls.Count == 1, Invariant($"{retentionCalls.Count} call(s)"));
}
finally
{
    if (Directory.Exists(flatFileDiRoot))
        Directory.Delete(flatFileDiRoot, recursive: true);
}

// The daily refresh (the hosting package), each setup with its repair service: a default and a keyed setup on a clock fixed at 12:00 on
// 2019-11-21 in Warsaw, past the refresh time, so each refreshes the test day at once and logs it; then they wait for the next day until
// they are stopped.
var dailyRefreshRoot = Path.Join(Path.GetTempPath(), "oun-aot-flat-file-hosting-" + Guid.NewGuid().ToString("N"));
try
{
    using var refreshLogs = new RefreshLoggerProvider(expected: 2);
    var refreshServices = new ServiceCollection();
    refreshServices.AddLogging(logging => logging.AddProvider(refreshLogs));
    refreshServices.AddSingleton<TimeProvider>(new SmokeClock());
    refreshServices.AddOpenUrzednikMFWhiteListFlatFile(options => options.WorkDirectory = Path.Join(dailyRefreshRoot, "work"))
        .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler())
        .UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileDiskStore, WhiteListFlatFileDiskStoreOptions>(options => options.Directory = Path.Join(dailyRefreshRoot, "hot"))
        .UseOpenUrzednikMFWhiteListFlatFileArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>(
            options => options.Directory = Path.Join(dailyRefreshRoot, "cold"));
    refreshServices.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant", options => options.WorkDirectory = Path.Join(dailyRefreshRoot, "tenant-work"))
        .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler())
        .UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileMemoryStore>()
        .UseOpenUrzednikMFWhiteListFlatFileArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>(
            options => options.Directory = Path.Join(dailyRefreshRoot, "tenant-cold"));
    refreshServices.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh();
    refreshServices.AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh("tenant", options => options.RefreshTime = TimeSpan.FromHours(6));
    await using var refreshProvider = refreshServices.BuildServiceProvider();
    var hostedServices = refreshProvider.GetServices<IHostedService>().ToList();
    foreach (var hostedService in hostedServices)
        await hostedService.StartAsync(CancellationToken.None);

    // Real time bounds the wait, so a service that never logs fails the check instead of hanging the job.
    var refreshed = await Task.WhenAny(refreshLogs.Completed, Task.Delay(TimeSpan.FromMinutes(1), TimeProvider.System)) == refreshLogs.Completed;
    foreach (var hostedService in hostedServices)
        await hostedService.StopAsync(CancellationToken.None);

    Check("hosting: mf white list flat file default and keyed daily refresh refresh the test day when they start",
        hostedServices.Count == 4 && refreshed, string.Join(" | ", refreshLogs.Messages));
}
finally
{
    if (Directory.Exists(dailyRefreshRoot))
        Directory.Delete(dailyRefreshRoot, recursive: true);
}

// 4. Metrics: MeterMetrics creates an instrument from a measurement and records its value and tags.
var measurements = new List<(string Instrument, double Value, int Tags)>();
using (var meterListener = new System.Diagnostics.Metrics.MeterListener())
{
    meterListener.InstrumentPublished = (instrument, l) => { if (instrument.Meter.Name == "OpenUrzednik.AotSmoke") l.EnableMeasurementEvents(instrument); };
    meterListener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => measurements.Add((instrument.Name, value, tags.Length)));
    meterListener.Start();
    MeterMetrics.GetShared("OpenUrzednik.AotSmoke").Record(new SmokeMeasurement());
}
Check("metrics: a histogram measurement reaches a MeterListener",
    measurements is [("openurzednik.smoke.duration", 0.25, 1)], string.Join(", ", measurements));

lock (operations)
    Check("metrics: operation durations reach the OpenUrzednik.Nbp meter", operations.Contains("openurzednik.client.operation.duration nbp.gold.latest"),
        string.Join(", ", operations));
lock (spans)
    Check("tracing: spans reach the OpenUrzednik.Nbp source", spans.Contains("nbp.gold.latest"), string.Join(", ", spans));

Console.WriteLine(failures == 0 ? "All checks passed." : Invariant($"{failures} check(s) failed."));
return failures == 0 ? 0 : 1;

internal sealed record LogEntry(EventId EventId, string Message, IReadOnlyList<string> StateKeys);

// Keeps every entry: the formatted message and the keys of the structured state.
internal sealed class RecordingLoggerProvider : ILoggerProvider, ILogger
{
    private readonly List<LogEntry> _entries = [];

    public IReadOnlyList<LogEntry> Entries
    {
        get { lock (_entries) return [.. _entries]; }
    }

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        var keys = state is IReadOnlyList<KeyValuePair<string, object?>> values ? values.Select(v => v.Key).ToList() : [];
        lock (_entries)
            _entries.Add(new LogEntry(eventId, formatter(state, exception), keys));
    }

    public void Dispose() { }
}

// Counts the daily refresh's RefreshSucceeded entries (2007) and keeps every message of its category, for the failure's detail.
internal sealed class RefreshLoggerProvider(int expected) : ILoggerProvider, ILogger
{
    private readonly List<string> _messages = [];
    private readonly TaskCompletionSource _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _succeeded;

    public Task Completed => _completed.Task;

    public IReadOnlyList<string> Messages
    {
        get { lock (_messages) return [.. _messages]; }
    }

    public ILogger CreateLogger(string categoryName)
        => categoryName == "OpenUrzednik.MF.WhiteList.FlatFile.Hosting.WhiteListFlatFileDailyRefreshService" ? this : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (_messages)
            _messages.Add(formatter(state, exception));
        if (eventId.Id == WhiteListFlatFileLogEvents.RefreshSucceeded && Interlocked.Increment(ref _succeeded) == expected)
            _completed.TrySetResult();
    }

    public void Dispose() { }
}

// A clock fixed at 12:00 on 2019-11-21 in Warsaw (the test day); its timers are the system's.
internal sealed class SmokeClock : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(2019, 11, 21, 11, 0, 0, TimeSpan.Zero);
}

// Answers by request path with an embedded fixture (a flat-file archive for any .7z path), or with a fixed status and body.
internal sealed class FixtureHandler(HttpStatusCode? status = null, string? resource = null, string? body = null) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath.TrimEnd('/');
        var name = resource ?? path switch
        {
            _ when path.EndsWith("/cenyzlota", StringComparison.Ordinal) => "gold-latest.json",
            _ when path.EndsWith("/rates/a/USD", StringComparison.OrdinalIgnoreCase) => "rates-a-latest.json",
            _ when path.EndsWith("/rates/c/USD", StringComparison.OrdinalIgnoreCase) => "rates-c-latest.json",
            _ when path.EndsWith("/tables/a", StringComparison.OrdinalIgnoreCase) => "tables-a-latest.json",
            _ when path.EndsWith("/tables/c", StringComparison.OrdinalIgnoreCase) => "tables-c-latest.json",
            _ when path.Contains("/api/search/nip/") => "wl-search-nip.json",
            _ when path.Contains("/api/check/nip/") => "wl-check-nip-assigned.json",
            _ when path.Contains("/api2/status/nip/") => "wl-status-nip-active.json",
            _ when path.Contains("/api/search/bank-account/") => "wl-search-bank-account.json",
            _ when path.Contains("/api/search/nips/") => "wl-search-nips.json",
            _ => null,
        };
        if (resource is null && body is null && path.EndsWith(".7z", StringComparison.Ordinal))
            return Task.FromResult(Respond(request, status ?? HttpStatusCode.OK, new ByteArrayContent(ReadBytes("flat-file-valid.7z"))));
        var content = body ?? (name is null ? null : Read(name));
        return Task.FromResult(content is null
            ? Respond(request, HttpStatusCode.NotImplemented, $"No fixture for {path}")
            : Respond(request, status ?? HttpStatusCode.OK, content));
    }

    // HttpClient owns and disposes the response.
    private static HttpResponseMessage Respond(HttpRequestMessage request, HttpStatusCode status, string content) =>
        new(status) { RequestMessage = request, Content = new StringContent(content) };

    private static HttpResponseMessage Respond(HttpRequestMessage request, HttpStatusCode status, HttpContent content) =>
        new(status) { RequestMessage = request, Content = content };

    private static byte[] ReadBytes(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing embedded fixture {name}");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static string Read(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing embedded fixture {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

// A measurement as the library creates them (theirs are internal to each provider).
// A retention policy of the app's own, which the DI package builds with ActivatorUtilities from a service of the container; it keeps
// the newest two days, as the default policy does, and counts its calls.
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The DI package creates it with ActivatorUtilities.")]
internal sealed class SmokeRetentionPolicy(SmokeRetentionCalls calls) : IWhiteListFlatFileRetentionPolicy
{
    private readonly WhiteListFlatFileNewestDaysRetentionPolicy _newest = new(2);

    public IReadOnlyList<DateTime> SelectDaysToDelete(WhiteListFlatFileRetentionContext context)
    {
        calls.Add();
        return _newest.SelectDaysToDelete(context);
    }
}

internal sealed class SmokeRetentionCalls
{
    private int _count;

    public int Count => Volatile.Read(ref _count);

    public void Add() => Interlocked.Increment(ref _count);
}

internal sealed class SmokeMeasurement : OpenUrzednik.Core.Telemetry.IOpenUrzednikHistogramMeasurement
{
    public string Name => "openurzednik.smoke.duration";
    public string Unit => "s";
    public string Description => "AOT smoke test.";
    public IReadOnlyList<KeyValuePair<string, object?>> Tags { get; } = [new("openurzednik.operation", "smoke")];
    public double Value => 0.25;
    public IReadOnlyList<double>? BucketBoundaries { get; } = [0.1, 1];
}

# OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection

🇵🇱 [Wersja polska (skrócona)](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection/README.pl.md)

> ⚠️ **Unofficial:** OpenUrzednik.NET is a community project. It is not affiliated with, authorized or endorsed by the Polish Ministry of Finance, the National Revenue Administration (KAS) or any other Polish public institution.

Work in progress, planned for 2.0.0, not published yet. This package registers the MF White List flat file from [OpenUrzednik.MF.WhiteList.FlatFile](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md) in Microsoft.Extensions.DependencyInjection: the verifier, the download client on a named `HttpClient`, the refresher and the disk stores, with validated options, logging, tracing and metrics. Each store, the archive format and the retention policy can be replaced with one call.

> Part of [OpenUrzednik.NET](https://github.com/milten89/OpenUrzednik.NET). See the [main README](https://github.com/milten89/OpenUrzednik.NET#readme) for an overview of the project.

## Installation

```bash
dotnet add package OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection
```

## Dependencies

| Package | Version |
|---|---|
| `Microsoft.Extensions.Http` | 10.0.x or later |
| `Microsoft.Extensions.Options` | 10.0.x or later |
| `Polly.Core` | 8.x |

`Polly.Core` is there for the exception types the package recognises when a resilience handler rejects a request. The package also depends on [OpenUrzednik.MF.WhiteList.FlatFile](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md), [OpenUrzednik.Extensions.Logging](https://www.nuget.org/packages/OpenUrzednik.Extensions.Logging) and [OpenUrzednik.Diagnostics](https://www.nuget.org/packages/OpenUrzednik.Diagnostics), which bring their own dependencies.

## Trimming and Native AOT

The .NET build (`net10.0`) is trimming- and Native AOT-compatible: publishing an app with trimming or Native AOT gives no warning from this package. CI checks it on every change, with a store, an archive format, a ministry archive store and a retention policy set through the `Use…` methods ([ADR-0014](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/adr/0014-trimming-and-native-aot.md)). The type parameters of the `Use…` methods keep their public constructors for the trimmer. The `netstandard2.0` build (.NET Framework) isn't covered.

## Usage

```csharp
builder.Services.AddOpenUrzednikMFWhiteListFlatFile(options => options.Profile = WhiteListFlatFileProfile.Memory);
```

```csharp
public sealed class PaymentCheck(IWhiteListFlatFileVerifier verifier)
{
    public Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>> CheckAsync(string nip, string account, DateTime date, CancellationToken cancellationToken)
        => verifier.CheckNipBankAccountAsync(nip, account, date, cancellationToken);
}
```

The verifier answers from the days in the hot store; a day the store doesn't have is a `WhiteListFlatFileDayNotFoundError`. Import the day with the refresher first, for example once a night from a background service, after the ministry publishes it (after midnight, Warsaw time):

```csharp
public sealed class FlatFileRefresh(IServiceScopeFactory scopes) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Run it on your own schedule; one refresh is shown.
        using var scope = scopes.CreateScope();
        var refresher = scope.ServiceProvider.GetRequiredService<IWhiteListFlatFileRefresher>();
        var result = await refresher.RefreshAsync(stoppingToken);
        // result.Value.Day is the imported day, result.Errors the reason it failed.
    }
}
```

For a daily refresh with retries in a host, use [OpenUrzednik.MF.WhiteList.FlatFile.Hosting](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.Hosting/README.md) instead (not published yet): `AddOpenUrzednikMFWhiteListFlatFileDailyRefresh()` adds a hosted service that does this every night.

`AddOpenUrzednikMFWhiteListFlatFile` registers:

| Service | Lifetime | What it is |
|---|---|---|
| `IWhiteListFlatFileVerifier`, `WhiteListFlatFileVerifier` | Singleton | The checks, on the hot store. One instance for both. |
| `IWhiteListFlatFileStore` | Singleton | The hot store: `WhiteListFlatFileDiskStore` unless you replace it. |
| `IWhiteListFlatFileArchiveStore` | Singleton | The cold cache, one archive per day for restores: `WhiteListFlatFileDiskArchiveStore` unless you replace it. |
| `IWhiteListFlatFileRefresher`, `WhiteListFlatFileRefresher` | Transient | Downloads or restores a day into the hot store and applies the limits. |
| `WhiteListFlatFileDownloadClient` | Transient | Downloads one day on the named `HttpClient` (`"OpenUrzednik.MF.WhiteList.FlatFile"`). |

The verifier and the stores are singletons, so the verifier checks the days the refresher imports into the same store, and the verifier can go into a singleton of yours. The refresher and the download client are transient, as clients of `IHttpClientFactory` are: don't keep them in a singleton, which would hold one `HttpClient` forever and miss DNS changes; resolve them from a scope for each run, as above. The container disposes the stores. Resolving a service creates no directory: the stores and the download client create theirs when they first write.

The built-in stores keep their days under the user's local application data (`OpenUrzednik/MF.WhiteList.FlatFile/hot` and `/cold`), and the download client prepares each day in `/work` next to them ([Work directory and disk space](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#work-directory-and-disk-space)). Set the directories through the store methods below and `WhiteListFlatFileOptions.WorkDirectory`; keep them on one volume.

## Choosing the stores

The returned builder has a method for each part you can replace. Each one returns the builder, so the calls chain:

```csharp
builder.Services.AddOpenUrzednikMFWhiteListFlatFile(options => options.WorkDirectory = "/var/lib/myapp/flat-file/work")
    .UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileDiskStore, WhiteListFlatFileDiskStoreOptions>(
        options => options.Directory = "/var/lib/myapp/flat-file/hot")
    .UseOpenUrzednikMFWhiteListFlatFileArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>(
        options => options.Directory = "/var/lib/myapp/flat-file/cold")
    .UseOpenUrzednikMFWhiteListFlatFileArchiveFormat<WhiteListFlatFileMinistryArchiveFormat>();
```

| Method | What it replaces |
|---|---|
| `UseOpenUrzednikMFWhiteListFlatFileStore<TStore, TOptions>(configure)` | The hot store, built with its options (`WhiteListFlatFileDiskStore` with `WhiteListFlatFileDiskStoreOptions` sets the built-in store's). |
| `UseOpenUrzednikMFWhiteListFlatFileStore<TStore>()` | The hot store, built without options, e.g. `WhiteListFlatFileMemoryStore`. |
| `UseOpenUrzednikMFWhiteListFlatFileArchiveStore<TStore, TOptions>(configure)` | The cold cache, built with its options. |
| `UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore<TStore, TOptions>(configure)` | Adds a second archive store, which keeps the ministry's original `.7z` of each downloaded day, unchanged, up to `MaxMinistryArchiveDays`; without it the refresher keeps none. The refresher also restores a day from this store when the cold cache's archives of the day are damaged and no download replaces them ([Damaged archives](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#damaged-archives)). |
| `UseOpenUrzednikMFWhiteListFlatFileArchiveFormat<TFormat>()` | The format the cold cache keeps: by default the binary day file (`WhiteListFlatFileBinaryArchiveFormat`), or the ministry's `.7z` (`WhiteListFlatFileMinistryArchiveFormat`). |
| `UseOpenUrzednikMFWhiteListFlatFileRetentionPolicy<TPolicy>()` | The policy that picks the hot store's days to delete: by default the newest `MaxStoreDays` stay. |

The library binds no configuration section and picks no store by name: every store your app may use is a type in your code, which keeps the app trimmable. To choose the store from your own settings, put an `if` around the call:

```csharp
var flatFile = builder.Services.AddOpenUrzednikMFWhiteListFlatFile();
if (builder.Configuration.GetValue<bool>("FlatFile:InMemory"))
    flatFile.UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileMemoryStore>();
else
    flatFile.UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileDiskStore, WhiteListFlatFileDiskStoreOptions>(
        options => options.Directory = builder.Configuration["FlatFile:StoreDirectory"]);
```

### Stores, formats and policies of your own

Each part is a singleton of its setup, created when it is first needed, once per container. The built-in disk stores are built by the package, which gives the hot store its logger and the profile's read method. Any other type is created by `ActivatorUtilities`: it calls the longest public constructor whose parameters it can fill, with the container's services (a `TimeProvider`, an `ILogger<T>`, your own services) and, for the methods with a `TOptions`, the options, which that constructor must take. When no public constructor fits, resolving the part throws an `InvalidOperationException`. The container disposes what it creates; `Use…ArchiveFormat`, `Use…RetentionPolicy` and `Use…MinistryArchiveStore` register their part as a keyed service, so they need a container that supports keyed services, as Microsoft's dependency injection 8.0 and later does.

The options of each store are named per setup and role, so the hot store, the cold cache and the ministry archive store of each setup have their own, even of one type. Set them through `configure`; a second call of a method replaces the part again, and the `configure` of each call still applies to its options type. The options of the built-in disk stores are validated at startup.

The ministry archive store and the cold cache can't share a directory: the refresher rejects two disk archive stores of one directory, and resolving it throws an `ArgumentException`. A `WhiteListFlatFileDiskArchiveStore` as the ministry archive store whose `Directory` you leave unset uses `OpenUrzednik/MF.WhiteList.FlatFile/originals` under the local application data, next to the default cold cache.

## Choosing a profile

`WhiteListFlatFileOptions.Profile` presets the options where speed costs memory or threads ([Choosing a profile](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#choosing-a-profile)). The package applies it to the hot disk store too, which takes no `WhiteListFlatFileOptions` itself: with `Memory` the store reads its day files with file reads (`WhiteListFlatFileReadMethod.RandomAccess`), with `Balanced` and `Speed` it maps them. A `ReadMethod` you set through `UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileDiskStore, WhiteListFlatFileDiskStoreOptions>` wins over the profile.

## Registration rules

- The services and their `HttpClient` are registered once. Calling `AddOpenUrzednikMFWhiteListFlatFile` again only adds its `configure` delegate to the options and returns the builder again.
- The components read the default (unnamed) `WhiteListFlatFileOptions` once per container, and all of them get that one instance. They don't pick up a later change, such as a configuration reload.
- Startup validation (`ValidateOnStart`) covers `WhiteListFlatFileOptions` and the options of the built-in disk stores in each role. Invalid options throw an `OptionsValidationException` when the host starts, or, if there is no host, when a component that takes them is first created.
- The named `HttpClient` is `WhiteListFlatFileServiceCollectionExtensions.HttpClientName` (`"OpenUrzednik.MF.WhiteList.FlatFile"`). Its `HttpClient.Timeout` is `WhiteListFlatFileOptions.Timeout`, or 30 minutes, the options' default, when you don't set it, so the client's own timeout doesn't cut a download short.
- A registered `TimeProvider` replaces `TimeProvider.System` in the verifier, the download client and the refresher: for "today" and for `WhiteListFlatFileOptions.Timeout`.
- A `Use…` method called on a builder that isn't one `AddOpenUrzednikMFWhiteListFlatFile` or `AddKeyedOpenUrzednikMFWhiteListFlatFile` returned throws an `InvalidOperationException`.

## Configuration binding

To read the options from configuration, bind `WhiteListFlatFileOptions` next to the registration:

```csharp
builder.Services.AddOptions<WhiteListFlatFileOptions>().BindConfiguration("FlatFile");
builder.Services.AddOpenUrzednikMFWhiteListFlatFile();
```

```json
{
  "FlatFile": {
    "Profile": "Memory",
    "WorkDirectory": "/var/lib/myapp/flat-file/work",
    "MaxStoreDays": 2
  }
}
```

A store's options are bound in its `configure`, e.g. `options => builder.Configuration.GetSection("FlatFile:Store").Bind(options)`. Both need the `Microsoft.Extensions.Options.ConfigurationExtensions` package, which ASP.NET Core apps already have. The configuration binder uses reflection; for trimming and Native AOT, enable the [configuration binder source generator](https://learn.microsoft.com/en-us/dotnet/core/extensions/configuration-generator).

## Several flat-file setups

To keep two flat-file setups in one app, for example one per tenant's directories, register each one under a key with `AddKeyedOpenUrzednikMFWhiteListFlatFile`. Each key gets its own `HttpClient`, options and stores, and the default registration can stay alongside:

```csharp
builder.Services.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant", options => options.WorkDirectory = "/var/lib/tenant/flat-file/work")
    .UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileDiskStore, WhiteListFlatFileDiskStoreOptions>(
        options => options.Directory = "/var/lib/tenant/flat-file/hot")
    .UseOpenUrzednikMFWhiteListFlatFileArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>(
        options => options.Directory = "/var/lib/tenant/flat-file/cold");
```

```csharp
public sealed class TenantCheck([FromKeyedServices("tenant")] IWhiteListFlatFileVerifier verifier)
{
    // ...
}
```

Give each key directories of its own. Two setups on the default directories share the stored days, and each one's limits trim the other's days. The registration rules above apply per key: a second call with the same key only adds its `configure` delegate, the options are named after the key and are read once, and invalid ones stop the app at startup. The key's `HttpClient` is named `WhiteListFlatFileServiceCollectionExtensions.HttpClientName + ":" + key` (`"OpenUrzednik.MF.WhiteList.FlatFile:tenant"`). Keyed services need a container that supports them, as Microsoft's dependency injection 8.0 and later does. The keyed components log under the same categories and trace on the same `OpenUrzednik.MF.WhiteList.FlatFile` source as the default ones.

## Resilience

The package adds no retries or timeouts. The download client resumes a broken download itself ([Resuming a broken download](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#resuming-a-broken-download)). If you add a resilience handler to the returned builder, give its total and attempt timeouts more time than `WhiteListFlatFileOptions.Timeout` and don't retry a 429, as the [flat-file README](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#timeouts-and-resilience) shows: the standard handler's defaults (10 s per attempt, 30 s in all) cancel a download of this size.

When the handler rejects a request, the download returns an error, not an exception: a timeout is a `RequestTimeoutError`, and an open circuit breaker or rate limiter is a `ServiceUnavailableError` (without a `statusCode`; its `Exception` is an `HttpRequestException` whose `InnerException` is the rejection). The package's handler sits outside every handler added to the `HttpClient`, so this also holds for a Polly v8 pipeline of your own in a `DelegatingHandler` (on .NET Framework, where `AddStandardResilienceHandler()` isn't supported). A download client you register yourself gets the same translation from `AddOpenUrzednikMFWhiteListFlatFileRejectionHandler()` on its builder; calling it more than once, or on the builder `AddOpenUrzednikMFWhiteListFlatFile()` returns, adds nothing.

## Logging and tracing

The components log through the registered `ILoggerFactory`, each under its full type name (e.g. `OpenUrzednik.MF.WhiteList.FlatFile.WhiteListFlatFileVerifier`). Spans go to the `OpenUrzednik.MF.WhiteList.FlatFile` source, which you enable in OpenTelemetry with `AddSource("OpenUrzednik.*")`. Operation durations go to an `OpenUrzednik.MF.WhiteList.FlatFile` meter on every target, .NET Framework included: the container's `IMeterFactory` meter when it has one (on .NET 8 and later `AddHttpClient()` registers it), else the shared one ([details](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.Diagnostics/README.md#with-dependency-injection)); enable it with `AddMeter("OpenUrzednik.*")`. The disk store logs only (`StoredDayDamaged`). The span names, tags, metrics and event ids are listed in the [telemetry reference](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#telemetry-reference).

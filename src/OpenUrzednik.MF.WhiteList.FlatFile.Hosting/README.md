# OpenUrzednik.MF.WhiteList.FlatFile.Hosting

🇵🇱 [Wersja polska (skrócona)](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.Hosting/README.pl.md)

> ⚠️ **Unofficial:** OpenUrzednik.NET is a community project. It is not affiliated with, authorized or endorsed by the Polish Ministry of Finance, the National Revenue Administration (KAS) or any other Polish public institution.

> 🆕 **Not published yet:** the flat-file packages ship together in 2.0.0. Until then they aren't on nuget.org, so `dotnet add package` and the links to the flat-file packages on nuget.org don't work yet.

Keeps the MF White List flat file of [OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection](https://www.nuget.org/packages/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection) up to date in a .NET generic host: a hosted service brings each day into the hot store after the ministry publishes it (after midnight, Warsaw time), retries with backoff while it isn't there yet, and logs each attempt.

> Part of [OpenUrzednik.NET](https://github.com/milten89/OpenUrzednik.NET). See the [main README](https://github.com/milten89/OpenUrzednik.NET#readme) for an overview of the project.

## Installation

```bash
dotnet add package OpenUrzednik.MF.WhiteList.FlatFile.Hosting
```

## Dependencies

| Package | Version |
|---|---|
| `Microsoft.Extensions.Hosting.Abstractions` | 10.0.0 or later |

The package also depends on [OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection](https://www.nuget.org/packages/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection), which brings its own dependencies.

## Trimming and Native AOT

The .NET build (`net10.0`) is trimming- and Native AOT-compatible: publishing an app with trimming or Native AOT gives no warning from this package. CI checks it on every change, with a default and a keyed daily refresh ([ADR-0014](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/adr/0014-trimming-and-native-aot.md)). The `netstandard2.0` build (.NET Framework) isn't covered.

## Usage

```csharp
builder.Services.AddOpenUrzednikMFWhiteListFlatFile(options => options.Profile = WhiteListFlatFileProfile.Memory);
builder.Services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh();
```

The first call registers the flat file (the verifier, the refresher and the stores); the second one adds a hosted service that refreshes it once a day. The second call alone registers the flat file too, with the default options, so one line is enough when the defaults fit. Check the days with `IWhiteListFlatFileVerifier`, as the [DI package's README](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection/README.md#usage) shows.

Each day:

1. The first attempt runs at `RefreshTime` in Warsaw time (00:05 by default), or as soon as the host starts when that time has passed. A day the hot store already has costs no download, so a restart doesn't download the day again.
2. A failed attempt (the file isn't published yet, a download error, a full disk) is retried after `RetryDelay` (5 minutes), doubled after each failure up to `MaxRetryDelay` (1 hour). A longer wait the server asks for in a rate limit's `Retry-After` is kept, and no wait goes past the next day's first attempt.
3. After `MaxRefreshAttempts` failed attempts (12), the service logs an error and waits for the next day. The next day starts its attempts anew.

Each attempt refreshes the Warsaw date it belongs to, through the setup's `IWhiteListFlatFileRefresher` resolved in a scope of its own. A registered `TimeProvider` replaces the system clock. The service waits at most an hour at a time, then reads the clock again, so a change of the system clock takes effect within an hour.

## Options

| Option | Default | Valid values |
|---|---|---|
| `RefreshTime` | 00:05 | At least 00:00, less than 24 hours. Warsaw time. |
| `RetryDelay` | 5 minutes | At least 1 minute, at most `MaxRetryDelay`. |
| `MaxRetryDelay` | 1 hour | At most 1 day. |
| `MaxRefreshAttempts` | 12 | At least 1. The day's first attempt counts. |

```csharp
builder.Services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh(options =>
{
    options.RefreshTime = new TimeSpan(1, 0, 0);
    options.MaxRefreshAttempts = 24;
});
```

Invalid options throw an `OptionsValidationException` when the host starts. Retries end at midnight in Warsaw, when the new date takes over and starts its attempts anew, so a late `RefreshTime` leaves less time for them: with 23:30, a day has 30 minutes of retries. A `RefreshTime` the clocks skip when daylight saving time starts (02:00–02:59 on the last Sunday of March) runs one hour later; one they repeat when it ends (02:00–02:59 on the last Sunday of October) runs once, at its second occurrence. Calling the method again only adds its `configure` delegate to the options; the service is registered once.

## Errors

The service handles two kinds of failure itself and retries both:

- An error the refresher returns, such as `WhiteListFlatFileNotPublishedError` before the ministry publishes the day.
- A local file-system failure (`IOException`, `UnauthorizedAccessException`), such as a full disk or a directory the process may not write.

Any other exception ends the service, and the host handles it as `HostOptions.BackgroundServiceExceptionBehavior` says: by default (`StopHost`) the host stops and logs the exception. Such an exception means a bug, for example a retention policy of your own that returns `null`. Stopping the host cancels the wait or the attempt in progress; the stores keep what they had.

Run one daily refresh per set of directories. Two processes (or two instances of a scaled-out app) refreshing the same stores both download the day; give one of them the refresh, or give each its own directories.

## Several flat-file setups

`AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh("tenant")` refreshes the setup of `AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant")`, and registers that setup when it isn't yet. Each key gets a hosted service of its own, with its own options, named after the key:

```csharp
builder.Services.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant", options => options.WorkDirectory = "/var/lib/tenant/flat-file/work");
builder.Services.AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh("tenant", options => options.RefreshTime = new TimeSpan(0, 30, 0));
```

## Without a host

The package needs a host that starts `IHostedService`s (the generic host, ASP.NET Core, a worker service). An app without one, or with a scheduler of its own (a cron job, Hangfire, Quartz.NET), calls `IWhiteListFlatFileRefresher.RefreshAsync` on its own schedule, as the [DI package's README](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection/README.md#usage) shows, and retries a failed refresh itself.

## Logging

The service logs through the registered `ILoggerFactory` under the category `OpenUrzednik.MF.WhiteList.FlatFile.Hosting.WhiteListFlatFileDailyRefreshService`. It starts no spans and records no metrics; the refresher it calls does both ([Logging and tracing](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection/README.md#logging-and-tracing)).

| Event (`WhiteListFlatFileLogEvents`) | Level | When |
|---|---|---|
| `RefreshSucceeded` (2007) | Information | The day is in the hot store, with where it came from and its numbers of entries. |
| `RefreshAttemptFailed` (2008) | Warning | An attempt returned an error; with its code and the time of the next attempt (UTC). |
| `RefreshFileSystemFailed` (2009) | Warning | An attempt failed on the local file system; with the exception and the time of the next attempt. |
| `RefreshGaveUp` (2010) | Error | The day's last attempt failed; the next one is at the next day's `RefreshTime`. |

No entry carries a NIP, an account number or a hash. Each one has the day and the attempt (2010: the number of attempts); 2008 adds the error code (not its message), 2008 to 2010 the time of the next attempt, 2009 the exception (its message and stack trace included), and 2007 where the day came from, its numbers of active and exempt entries and the number of days the limits deleted.

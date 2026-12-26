# OpenUrzednik.Nbp

🇵🇱 [Wersja polska (skrócona)](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.Nbp/README.pl.md)

> ⚠️ **Unofficial:** OpenUrzednik.NET is a community project. It is not affiliated with, authorized or endorsed by Narodowy Bank Polski (NBP) or any other Polish public institution.

**NBP** (Narodowy Bank Polski, the National Bank of Poland) client for OpenUrzednik.NET: exchange rates and gold prices from the NBP API.

> Part of [OpenUrzednik.NET](https://github.com/milten89/OpenUrzednik.NET). See the [main README](https://github.com/milten89/OpenUrzednik.NET#readme) for an overview of the project.

## Installation

```bash
dotnet add package OpenUrzednik.Nbp
```

Requires [OpenUrzednik.Core](https://www.nuget.org/packages/OpenUrzednik.Core) and [OpenUrzednik.Transport.Http](https://www.nuget.org/packages/OpenUrzednik.Transport.Http) (NuGet installs them as dependencies).

## Usage

The simplest case: the default NBP API address and the `HttpClient`'s timeout.

```csharp
using var httpClient = new HttpClient();
var client = new NbpGoldPriceClient(httpClient);

var result = await client.GetLatestAsync();
if (result.IsSuccess)
    Console.WriteLine($"{result.Value.Date:yyyy-MM-dd}: {result.Value.Price} zł");
else
    Console.WriteLine(result.Errors[0].Message);
```

Pass your own address (e.g. a proxy or an API gateway) and timeout in `NbpOptions`. The client doesn't change the `HttpClient`, so you can share it with other code:

```csharp
var client = new NbpCurrencyExchangeRateClient(httpClient, new NbpOptions
{
    ApiUrl = "https://proxy.example.com/nbp/",
    Timeout = TimeSpan.FromSeconds(5),
});
```

With a DI container, use [OpenUrzednik.Nbp.DependencyInjection](https://www.nuget.org/packages/OpenUrzednik.Nbp.DependencyInjection): `builder.Services.AddOpenUrzednikNbp()` registers all three clients, and `.AddStandardResilienceHandler()` adds retries.

The client takes the API address from the first place that sets one: `NbpOptions.ApiUrl`, `HttpClient.BaseAddress`, and finally the default `https://api.nbp.pl/api/`. If you don't set `NbpOptions.Timeout`, the `HttpClient`'s timeout applies (100 s by default). `NbpOptions.Timeout` can shorten that limit but not extend it, because `HttpClient.Timeout` still applies until the response headers arrive. The API address must be an absolute `https` URL without a query (`?…`) or a fragment (`#…`): the constructor throws an `ArgumentException` for any other scheme, for `NbpOptions.ApiUrl` and for `HttpClient.BaseAddress` alike.

Errors such as missing data, an exceeded rate limit, a timeout or an invalid currency code come back in the result, not as exceptions. If you prefer exceptions, call `EnsureSuccess()` on the result. A `null` currency code or an undefined `TableType` is a programming error: the method throws `ArgumentNullException` or `ArgumentOutOfRangeException` right away, before it returns a task. A resilience handler's rejections (timeout, open circuit breaker, rate limiter) become errors when the clients come from the DI package (`AddOpenUrzednikNbp()` or `AddKeyedOpenUrzednikNbp()`), or when you call `AddOpenUrzednikNbpRejectionHandler()` on your own client's builder; otherwise they come out as Polly exceptions.

## Methods

Each client has the same groups of methods; every method takes a `CancellationToken` last. `TableType` is `A` (common currencies, the default for rates) or `B` (less common currencies); table C (buy and sell rates) has its own `GetBuySell…` methods.

| Group | `NbpCurrencyExchangeRateClient` | `NbpExchangeRateTableClient` | `NbpGoldPriceClient` |
|---|---|---|---|
| Latest | `GetLatestAsync(currency, table)`, `GetBuySellLatestAsync(currency)` | `GetLatestAsync(table)`, `GetBuySellLatestAsync()` | `GetLatestAsync()` |
| Today | `GetTodayAsync(currency, table)`, `GetBuySellTodayAsync(currency)` | `GetTodayAsync(table)`, `GetBuySellTodayAsync()` | `GetTodayAsync()` |
| One date | `GetAsync(currency, date, table)`, `GetBuySellAsync(currency, date)` | `GetAsync(table, date)`, `GetBuySellAsync(date)` | `GetAsync(date)` |
| Date range | `GetAsync(currency, from, to, table)`, `GetBuySellAsync(currency, from, to)` | `GetAsync(table, from, to)`, `GetBuySellAsync(from, to)` | `GetAsync(from, to)` |
| Last N | `GetTopCountAsync(currency, topCount, table)`, `GetBuySellTopCountAsync(currency, topCount)` | `GetTopCountAsync(table, topCount)`, `GetBuySellTopCountAsync(topCount)` | `GetTopCountAsync(topCount)` |
| Last before a date | `GetLastPublishedBeforeAsync(currency, date, table)`, `GetBuySellLastPublishedBeforeAsync(currency, date)` | `GetLastPublishedBeforeAsync(table, date)`, `GetBuySellLastPublishedBeforeAsync(date)` | `GetLastPublishedBeforeAsync(date)` |

The currency client returns one currency's rates (`CurrencyExchangeRates`, with a `Rates` list), the table client whole tables (`ExchangeRateTable`) and the gold client gold prices (`GoldPrice`). A range keeps the order NBP returns, which today is ascending by date. `GetLastPublishedBeforeAsync` returns a single item: one table, one gold price, or a `CurrencyExchangeRates` with exactly one rate.

## Data availability and limits

**Publication.** Times are Europe/Warsaw time.

- Table A: business days, between 11:45 and 12:15.
- Table B: Wednesdays, between 11:45 and 12:15, or the previous business day when Wednesday is a holiday.
- Table C (buy and sell): business days, between 7:45 and 8:15.
- Gold prices: business days, at about 8:00. NBP doesn't document this hour. We observed it on the API.

`Get…TodayAsync` returns a `NotFoundError` until the day's publication, and on days without one. `GetLatestAsync` returns the most recent published value.

**Limits.** The client checks these before it sends a request; a violation comes back as a `ValidationError` with the rejected value's type: `ValidationError<DateTime>` for a date, `ValidationError<int>` for a top count, `ValidationError<string>` for a currency code, and `RangeValidationError<DateTime>` naming `from` and `to` for a date range.

| What | Limit |
|---|---|
| Earliest date | 2002-01-02 for rates and tables, 2013-01-02 for gold |
| Latest date | Today's date in Europe/Warsaw, not in the caller's time zone or UTC |
| Top count | 1 to 255 for rates and gold; for tables, 1 to 67 for A and C, 1 to 14 for B |
| Date range | `to - from` at most 367 days for rates and gold, 93 days for tables |
| Currency code | 3 letters, upper or lower case |

In a range method, `from` may be earlier than the earliest date: only `to` is checked against the earliest date and against today. `from` later than `to` is a validation error. In `Get…LastPublishedBeforeAsync`, the client checks the day before `date` the same way, so `date` must be later than the earliest date and not later than tomorrow. With tomorrow, the result is today's publication once it is out (see the publication times above), and the one before until then.

**Empty answers.** A date or range with no publication (a weekend, a holiday, a date before the table existed) is a `NotFoundError`: NBP answers it with an HTTP 404 (the error is then an `HttpNotFoundError`, with the status code) or with an empty list. See [Errors](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.Core/README.md#errors) for the other error types. NBP describes its API in the [official documentation](https://api.nbp.pl/en.html).

**Currency names before 2004-05-04.** Tables A and C published before 2004-05-04 (up to 85/A/NBP/2004 and 85/C/NBP/2004) give the country, not the currency name, so `CurrencyName` is an empty string there; `CurrencyCode` and the rates are filled in as usual. Table B always has the name. In `CurrencyExchangeRates` and `BuySellExchangeRates`, NBP takes the name from the earliest rate in the answer: a range or a `Get…LastPublishedBeforeAsync` window whose earliest rate was published before 2004-05-04 has an empty name for all its rates, including the later ones.

## The last rate before a date

Many Polish tax and accounting rules use the NBP rate from the last business day before a given day, for example the day of an invoice or a payment. `GetLastPublishedBeforeAsync` returns the last publication before `date`, never the one on `date` itself: for a Monday you usually get the previous Friday's rate, even after NBP has published Monday's.

```csharp
var result = await client.GetLastPublishedBeforeAsync("USD", new DateTime(2026, 3, 16));
if (result.IsSuccess)
{
    var rate = result.Value.Rates[0];
    Console.WriteLine($"{rate.TableId}, {rate.PublicationDate:yyyy-MM-dd}: {rate.Price}");
}
else
{
    Console.WriteLine(result.Errors[0].Message);
}
```

The client sends one range request that ends the day before `date` and returns the item with the latest publication date. The range covers 14 days for tables A and C and for gold, and 28 days for table B, which NBP publishes once a week. No gap between NBP publications is that long, so a `NotFoundError` means NBP published nothing in the range, for example before the first table or gold price.

For table B, pass `TableType.B`. For buy and sell rates, call `GetBuySellLastPublishedBeforeAsync(currency, date)`; the rate has `Ask` and `Bid`. The table and gold clients have the same methods. Only the date part of `date` counts, as in every other method.

## HttpClient and thread safety

The clients don't own the `HttpClient`, never change it and aren't `IDisposable`. Create one `HttpClient` for the application, or take it from `IHttpClientFactory` (the [DependencyInjection package](https://www.nuget.org/packages/OpenUrzednik.Nbp.DependencyInjection) does that), and share it. Don't create an `HttpClient` per request: it exhausts sockets.

The clients are thread-safe: create one client per `HttpClient` and share it across threads and concurrent calls.

## Compatibility

Minor versions may add methods to the client interfaces, properties to the models and options to `NbpOptions` ([ADR-0029](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/adr/0029-compatibility-policy-with-marked-caller-only-interfaces.md)). The clients and `NbpOptions` are `sealed`: to swap or wrap a client, use its interface (`INbpGoldPriceClient` and the others). If you implement an interface yourself, a new method breaks your build until you add it; a `throw new NotImplementedException();` stub is enough for methods you don't call. An implementation compiled against an older version, e.g. in another package, has to be rebuilt. New model properties are `init` properties (set them in an object initializer or with `with`); the positional constructors and `Deconstruct` don't change.

The .NET build (`net10.0`) is trimming- and Native AOT-compatible: publishing an app with trimming or Native AOT gives no warning from this package. CI checks it on every change ([ADR-0014](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/adr/0014-trimming-and-native-aot.md)). The `netstandard2.0` build (.NET Framework) isn't covered.

## API gateways

For most gateways in front of the NBP API, `NbpOptions.ApiUrl` is enough: the client appends the NBP paths (e.g. `exchangerates/rates/a/USD`) to it. If the gateway renames paths or needs a query parameter, rewrite the request in a `DelegatingHandler`. The paths the client builds aren't configurable in any other way.

```csharp
sealed class NbpGatewayHandler : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = new UriBuilder(request.RequestUri!);
        uri.Path = uri.Path.Replace("/exchangerates/", "/fx/");
        uri.Query = string.IsNullOrEmpty(uri.Query) ? "api-version=1" : uri.Query.TrimStart('?') + "&api-version=1";
        request.RequestUri = uri.Uri;
        return base.SendAsync(request, cancellationToken);
    }
}
```

```csharp
using var httpClient = new HttpClient(new NbpGatewayHandler { InnerHandler = new HttpClientHandler() });
var client = new NbpCurrencyExchangeRateClient(httpClient, new NbpOptions { ApiUrl = "https://gateway.example.com/nbp/" });
// GetLatestAsync("USD") requests https://gateway.example.com/nbp/fx/rates/a/USD?api-version=1
```

With `AddOpenUrzednikNbp()`, add the handler with `.AddHttpMessageHandler(() => new NbpGatewayHandler())`. Spans still show the NBP path (`url.path`) and the configured host and port (`server.address`, `server.port`), because the client tags them before the handler runs; error messages show the configured address too (a query as `?*`), and only a transport exception's message may name the rewritten host.

## Dates and .NET Framework

Dates are `DateTime` on every target: methods take a `DateTime` and the models return one (e.g. `GoldPrice.Date`). Only the date counts: the client ignores the time of day and `DateTime.Kind`, and returned dates have the time `00:00` and `DateTimeKind.Unspecified`. On .NET 10 and later you can also pass a `DateOnly` (extension methods in `OpenUrzednik.Nbp`).

The package also runs on .NET Framework 4.7.2 or later (through `netstandard2.0`) with the same API, so a `netstandard2.0` library that uses it works in .NET Framework and .NET apps alike.

## Logging and tracing

The clients' last constructor parameter, `telemetry`, takes an `OpenUrzednikTelemetry` with `Logger`, `TraceSource` and `Metrics` properties (pass `null` for `options` and `timeProvider` to keep their defaults); a property you leave `null` keeps its default. Without a logger they log nothing. Without a trace source, on .NET 10 and later they record spans on the `OpenUrzednik.Nbp` `ActivitySource` (`NbpTelemetry.SourceName`), which costs nothing while no one listens to it; on the `netstandard2.0` build (.NET Framework, .NET 8 and .NET 9) they record none. To use `ILogger` and OpenTelemetry, install the [OpenUrzednik.Extensions.Logging](https://www.nuget.org/packages/OpenUrzednik.Extensions.Logging) and [OpenUrzednik.Diagnostics](https://www.nuget.org/packages/OpenUrzednik.Diagnostics) adapters:

```csharp
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Diagnostics;
using OpenUrzednik.Extensions.Logging;
using OpenUrzednik.Nbp;

var client = new NbpGoldPriceClient(httpClient, options: null, timeProvider: null, telemetry: new OpenUrzednikTelemetry
{
    Logger = loggerFactory.CreateOpenUrzednikLogger<NbpGoldPriceClient>(),
    TraceSource = ActivityTraceSource.GetShared(NbpTelemetry.SourceName),
    Metrics = MeterMetrics.GetShared(NbpTelemetry.SourceName),
});
```

On .NET 10 and later the `TraceSource` and `Metrics` lines are optional; to turn spans off, set `TraceSource = NullOpenUrzednikTraceSource.Instance`. Subscribe with `AddSource("OpenUrzednik.*")` or `AddSource(NbpTelemetry.SourceName)`. Logs go to a category named after the client's full type name (e.g. `OpenUrzednik.Nbp.NbpGoldPriceClient`).

Without `Metrics`, on .NET 10 and later the clients record each operation's duration on the `OpenUrzednik.Nbp` `Meter`, which costs nothing while no one listens to it; on the `netstandard2.0` build (.NET Framework, .NET 8 and .NET 9) they record none. Set `Metrics = MeterMetrics.GetShared(NbpTelemetry.SourceName)` (OpenUrzednik.Diagnostics) to record on the `netstandard2.0` build too (the DI package passes metrics for you, [on its container's meter factory when it has one](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.Diagnostics/README.md#with-dependency-injection)), and subscribe with `AddMeter("OpenUrzednik.*")` or `AddMeter(NbpTelemetry.SourceName)`.

2.0 removed the 1.0 constructor with `logger` and `traceSource` parameters: pass them in an `OpenUrzednikTelemetry`, as above. The clients use their own interfaces (`IOpenUrzednikLogger`, `IOpenUrzednikTraceSource` and `IOpenUrzednikMetrics` from OpenUrzednik.Core), not `ILogger`, `ActivitySource` and `Meter`. So this package needs neither `Microsoft.Extensions.Logging.Abstractions` nor any other logging or tracing package. Only the adapters connect it to `ILogger`, `ActivitySource` and `Meter`.

## Telemetry reference

Within a major version, the names below don't change: the source and meter, span names, the metric's name, unit and tags, `error.type` values, logger categories and event ids. Minor versions may add spans, metrics, tags and events. Log message text and properties may change in any version, so filter logs by event id, not by text.

### Spans

Each client method starts one span on the `OpenUrzednik.Nbp` source, with the HTTP request as its child `nbp.http.get`. All spans are of kind `Internal`.

| Span | Client and methods | Tags |
|---|---|---|
| `nbp.currency.latest`, `.today` | `NbpCurrencyExchangeRateClient.GetLatestAsync`, `GetTodayAsync` | `nbp.currency`, `nbp.table` |
| `nbp.currency.top_count` | `GetTopCountAsync` | `nbp.currency`, `nbp.table`, `nbp.top_count` |
| `nbp.currency.date` | `GetAsync(currency, date)` | `nbp.currency`, `nbp.table`, `nbp.date` |
| `nbp.currency.range` | `GetAsync(currency, from, to)` | `nbp.currency`, `nbp.table`, `nbp.from`, `nbp.to` |
| `nbp.currency.last_published_before` | `GetLastPublishedBeforeAsync(currency, date)` | `nbp.currency`, `nbp.table`, `nbp.date` |
| `nbp.currency.buy_sell_latest`, `.buy_sell_today` | `GetBuySellLatestAsync`, `GetBuySellTodayAsync` | `nbp.currency` |
| `nbp.currency.buy_sell_top_count` | `GetBuySellTopCountAsync` | `nbp.currency`, `nbp.top_count` |
| `nbp.currency.buy_sell_date` | `GetBuySellAsync(currency, date)` | `nbp.currency`, `nbp.date` |
| `nbp.currency.buy_sell_range` | `GetBuySellAsync(currency, from, to)` | `nbp.currency`, `nbp.from`, `nbp.to` |
| `nbp.currency.buy_sell_last_published_before` | `GetBuySellLastPublishedBeforeAsync(currency, date)` | `nbp.currency`, `nbp.date` |
| `nbp.table.latest`, `.today` | `NbpExchangeRateTableClient.GetLatestAsync`, `GetTodayAsync` | `nbp.table` |
| `nbp.table.top_count` | `GetTopCountAsync` | `nbp.table`, `nbp.top_count` |
| `nbp.table.date` | `GetAsync(table, date)` | `nbp.table`, `nbp.date` |
| `nbp.table.range` | `GetAsync(table, from, to)` | `nbp.table`, `nbp.from`, `nbp.to` |
| `nbp.table.last_published_before` | `GetLastPublishedBeforeAsync(table, date)` | `nbp.table`, `nbp.date` |
| `nbp.table.buy_sell_latest`, `.buy_sell_today` | `GetBuySellLatestAsync`, `GetBuySellTodayAsync` | none |
| `nbp.table.buy_sell_top_count` | `GetBuySellTopCountAsync` | `nbp.top_count` |
| `nbp.table.buy_sell_date` | `GetBuySellAsync(date)` | `nbp.date` |
| `nbp.table.buy_sell_range` | `GetBuySellAsync(from, to)` | `nbp.from`, `nbp.to` |
| `nbp.table.buy_sell_last_published_before` | `GetBuySellLastPublishedBeforeAsync(date)` | `nbp.date` |
| `nbp.gold.latest`, `.today` | `NbpGoldPriceClient.GetLatestAsync`, `GetTodayAsync` | none |
| `nbp.gold.top_count` | `GetTopCountAsync` | `nbp.top_count` |
| `nbp.gold.date` | `GetAsync(date)` | `nbp.date` |
| `nbp.gold.range` | `GetAsync(from, to)` | `nbp.from`, `nbp.to` |
| `nbp.gold.last_published_before` | `GetLastPublishedBeforeAsync(date)` | `nbp.date` |
| `nbp.http.get` | the request of any method | `http.request.method`, `server.address` (e.g. `api.nbp.pl`, or the `ApiUrl` host), `server.port` (always set, e.g. `443`), `url.path` (e.g. `/api/cenyzlota`), `http.response.status_code` |

Tag values: `nbp.currency` is the code as passed (e.g. `USD`), `nbp.table` the table (`A` or `B`), `nbp.top_count` a number, and `nbp.date`, `nbp.from` and `nbp.to` dates as `yyyy-MM-dd`. In the `last_published_before` spans, `nbp.date` is the date passed to the method, not the end of the requested range. A failed span has the `Error` status and an `error.type` tag with the error code (see [Errors](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.Core/README.md#errors)). A method that throws, a cancelled call included, gets `error.type` `_OTHER`, and so does its `nbp.http.get` span.

### Metrics

Each client method records one measurement on the `OpenUrzednik.Nbp` meter when it ends, while its span is still current (so exemplars can link to the trace).

| Instrument | Kind, unit | Tags |
|---|---|---|
| `openurzednik.client.operation.duration` | histogram, seconds (`s`) | `openurzednik.operation` (the method's span name above, e.g. `nbp.gold.latest`), `openurzednik.provider` (`nbp`), `error.type` (only on failure), `server.address`, `server.port` |

The duration is exactly the span's when the operation is traced, and otherwise measured with the client's `TimeProvider`. `error.type` is the first error's code (as on the span), or `_OTHER` when the method threw, e.g. because the caller cancelled it. `notFound` is a normal answer, not an outage: a day without a publication (a weekend, a holiday) comes back as a `NotFoundError`, so leave it out of error-rate alerts (`error.type != notFound`). A wrong `ApiUrl` or a gateway that answers 404 is `notFound` too: alert when every call of a working day ends with `notFound`, which publication gaps never cause. The suggested bucket boundaries (OpenTelemetry's for RPC calls, 0.1 ms to 60 s) apply on every target.

### Log events

Every entry has an event id; `NbpLogEvents` lists them as constants, and the event name is the constant's name (`EventId(1001, "RequestTimedOut")`). The ids are the same in every client. The `{provider}` property is `nbp`.

| Id | Name | Level | When |
|---|---|---|---|
| 1001 | `RequestTimedOut` | Warning | A request timed out (`NbpOptions.Timeout`, `HttpClient.Timeout` or a resilience handler's timeout). |
| 1002 | `ConnectionFailed` | Warning | The API couldn't be reached (DNS, TLS, connection) or the body read broke. |
| 1003 | `RequestRejected` | Warning | A resilience handler rejected the request (open circuit breaker, rate limiter). |
| 1101 | `NotFound` | Debug | The API returned 404. |
| 1102 | `BadRequest` | Warning | The API returned 400. |
| 1103 | `Unauthorized` | Warning | The API returned 401 or 403. |
| 1104 | `RequestTimeoutStatus` | Warning | The API returned 408. |
| 1105 | `RateLimited` | Warning | The API returned 429. |
| 1106 | `ServiceUnavailable` | Warning | The API returned a 5xx status. |
| 1107 | `UnexpectedStatus` | Warning | The API returned another non-success status. |
| 1108 | `ErrorResponse` | Warning | Reserved for providers that map error bodies themselves; NBP doesn't. |
| 1109 | `ErrorBodyUnreadable` | Debug | The body of an error response couldn't be read. |
| 1201 | `EmptyResponse` | Error | A success response had no payload. |
| 1202 | `DeserializationFailed` | Error | A success response wasn't the expected JSON. |
| 1203 | `DecodingFailed` | Error | A success response declared a charset that can't be decoded, or its compressed body couldn't be decompressed. |
| 2001 | `ValidationFailed` | Debug | The arguments failed validation; no request was sent. |
| 2002 | `NoData` | Debug | The API returned an empty array: no data for the date or range. |
| 2003 | `MappingFailed` | Error | A response lacked data the model needs. |

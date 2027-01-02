# OpenUrzednik.MF.WhiteList.FlatFile

> ⚠️ **Unofficial:** OpenUrzednik.NET is a community project. It is not affiliated with, authorized or endorsed by the Polish Ministry of Finance, the National Revenue Administration (KAS) or any other Polish public institution.

Work in progress, planned for 2.0.0, not published yet. This package will check a NIP and a bank account against the daily [flat file](https://www.gov.pl/web/kas/plik-plaski) of the Ministry of Finance's VAT taxpayers list (Wykaz podatników VAT), a 7z archive, without calling the White List API. It reads the archive with [SharpCompress](https://github.com/adamhathcock/sharpcompress) and reuses the models of [OpenUrzednik.MF.WhiteList](https://www.nuget.org/packages/OpenUrzednik.MF.WhiteList).

> Part of [OpenUrzednik.NET](https://github.com/milten89/OpenUrzednik.NET). See the [main README](https://github.com/milten89/OpenUrzednik.NET#readme) for an overview of the project.

## Getting a day

`WhiteListFlatFileDownloadClient` turns one day of the flat file into a verified `WhiteListFlatFileDay`. Its three methods each return an `OpenUrzednikResult<WhiteListFlatFileDay>`:

- `DownloadAsync(DateTime date, …)` downloads `yyyyMMdd.7z` from the ministry (`https://wykazpodatnikowvat.mf.gov.pl/plikplaski/`).
- `OpenArchiveAsync(DateTime date, Stream archive, …)` opens a 7z archive you kept elsewhere.
- `OpenBinaryAsync(DateTime date, Stream file, …)` opens a day kept in the library's binary day file.

```csharp
using OpenUrzednik.MF.WhiteList.FlatFile;

var client = new WhiteListFlatFileDownloadClient(httpClient);

var result = await client.DownloadAsync(new DateTime(2026, 12, 13), cancellationToken);
if (result.IsSuccess)
{
    using var day = result.Value; // disposing the day deletes its working file
    Console.WriteLine($"{day.Date:yyyy-MM-dd}: {day.ActiveCount} active, {day.ExemptCount} exempt, {day.Masks.Count} masks");
}
```

Each method checks the data before it returns a day. For an archive it checks the JSON against the `.sha512sum` entry, the day in the JSON's header, the sort order of both lists and the limits, and then checks the day file it decoded the archive into as it checks a binary day file, so a file damaged on the way to the disk is rejected and deleted. For a binary day file it checks the header, the counts against the length, the XXH128 of the header and the block table, the XXH3-64 of each 4 KiB block, the sort order, both prefix indexes and the masks. The `date` you pass is the day you expect, so a file of another day is a `WhiteListFlatFileDateMismatchError`. On .NET 10 and later, `WhiteListFlatFileDateOnlyExtensions` adds `DateOnly` overloads of the three methods.

The ministry generates a day's archive the evening before, publishes it after midnight (Warsaw time) and keeps the last 30 days. `DownloadAsync` accepts any day up to tomorrow by the Warsaw calendar; a later day is a `ValidationError<DateTime>`, and no request is sent. Downloads may be limited, and a block is lifted about midnight. The archive is about 250 MB today; the client accepts at most 1 GiB.

### Work directory and disk space

The archive and the day's working file are prepared in `WhiteListFlatFileOptions.WorkDirectory`. By default that is `OpenUrzednik/MF.WhiteList.FlatFile/work` under the user's local application data (`Environment.SpecialFolder.LocalApplicationData`), never the temp folder. Preparing a day needs about 0.5 GB of free space: the archive while it is decoded, and the working file. The archive copy is deleted when the call ends, whatever the outcome. The working file stays only on success, until you dispose the day.

The client throws for file-system failures instead of returning them as errors: an `IOException` or `UnauthorizedAccessException` from the work directory (a full disk, missing permissions) propagates from all three methods, and so does a failure to read the stream you pass to `OpenArchiveAsync` or `OpenBinaryAsync`.

### Errors

| Error | When |
|---|---|
| `ValidationError<DateTime>` | `DownloadAsync` of a day after tomorrow. No request is sent. |
| `WhiteListFlatFileNotPublishedError` (an `HttpNotFoundError`) | A 404 for today or tomorrow: the day isn't published yet. Try again later. |
| `WhiteListFlatFileExpiredError` (an `HttpNotFoundError`) | A 404 for a day more than 30 days back: the ministry deleted it. Retrying won't help. |
| `HttpNotFoundError` | A 404 for a day in between, which the ministry should still have (a wrong `DownloadUrl`, a proxy). |
| `WhiteListFlatFileRateLimitExceededError` (an `HttpRateLimitExceededError`) | A 429, the download limit. `RetryAfter` is the server's `Retry-After`, or else the time until midnight in Warsaw, and then `RetryAfterEstimated` is `true`. |
| `RequestTimeoutError`, `ConnectionFailedError`, other HTTP errors | The download timed out, the host couldn't be reached, or it answered another status. A `ConnectionFailedError` is also a body that broke or ended before its `Content-Length` and couldn't resume, or broke again after the last resume allowed (see [Resuming a broken download](#resuming-a-broken-download)). |
| `SerializationError` | An archive over 1 GiB, one that isn't a readable 7z archive of the day's JSON, or a binary day file longer than any valid one (about 8 GiB). Also a resume answered with a `206` that isn't the rest of the archive: another `Content-Range`, or a body that runs past it. |
| `WhiteListFlatFileDateMismatchError`, `WhiteListFlatFileChecksumMismatchError`, `WhiteListFlatFileChecksumMissingError`, `WhiteListFlatFileChecksumInvalidError`, `WhiteListFlatFileNotSortedError`, `WhiteListFlatFileHeaderInvalidError`, `WhiteListFlatFileCountMismatchError`, `WhiteListFlatFileBlockDamagedError` | The data arrived but failed a check. All of them are `IntegrityCheckFailedError`s. `WhiteListFlatFileBlockDamagedError` carries the offset of the 4 KiB block of a binary day file that doesn't match its checksum (`OffsetMetadataKey`). |

### Timeouts and resilience

`WhiteListFlatFileOptions.Timeout` covers the whole download, the body included. It defaults to 30 minutes and doesn't fall back to `HttpClient.Timeout`, which still limits the wait for the response headers. If you add a resilience handler to the client's `HttpClient`, raise its total and attempt timeouts above the options' timeout: the standard handler's defaults (10 s per attempt, 30 s in all) cancel a download of this size.

```csharp
services.AddHttpClient("flat-file")
    .AddStandardResilienceHandler(options =>
    {
        options.AttemptTimeout.Timeout = TimeSpan.FromMinutes(35);
        options.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(40);
        options.CircuitBreaker.SamplingDuration = TimeSpan.FromMinutes(70); // at least twice the attempt timeout
        // The default retries a 429 too; keep it for other transient failures only.
        options.Retry.ShouldHandle = args => ValueTask.FromResult(
            args.Outcome.Result?.StatusCode != HttpStatusCode.TooManyRequests && HttpClientResiliencePredicates.IsTransient(args.Outcome));
    });

// Later, with the IHttpClientFactory:
var client = new WhiteListFlatFileDownloadClient(httpClientFactory.CreateClient("flat-file"));
```

Don't retry a 429: the host may block the address until midnight, and a retry may extend the block. The standard handler retries 408, 429 and 5xx by default, so the snippet above takes 429 out of its retry filter. The handler validates its options on start: the attempt timeout may not exceed the total timeout, and the circuit breaker's sampling duration must be at least twice the attempt timeout.

### Resuming a broken download

When the connection breaks while the archive streams, or the body ends before its `Content-Length`, the client asks the host for the rest with HTTP `Range` instead of downloading the whole archive again. `WhiteListFlatFileOptions.MaxDownloadResumes` sets how many times one download may resume: 3 by default, 0 to switch it off. Each resume is another request, which may count against the host's download limit.

A download resumes only when the broken request wrote at least one byte but not the whole archive, and the `200` it came from had a `Content-Length`, `Accept-Ranges: bytes` and a strong validator: a strong `ETag`, or else, with no `ETag` at all, a `Last-Modified` at least one second before the response's `Date`. A weak `ETag` rules a resume out. The ministry's host answers with what a resume needs: a `HEAD` of 29.12.2026's archive on that day (#457) got a `200` with `Accept-Ranges: bytes`, a `Content-Length` of 249 242 039 bytes, a `Last-Modified` of 28.12.2026 21:19:59 GMT, a `Date` about 11 hours later and no `ETag`. A plain `GET` wasn't fetched for this, to avoid a full download. The resume asks for the rest with `Range: bytes=<written>-` and `If-Range`, at once and within the same `Timeout`, which covers every request of the download:

- A `206` with exactly the rest of the archive is appended to the bytes written. A `206` that ends before the rest does broke too, and resumes again.
- A `200` means the archive changed since the first bytes: the client drops them and copies the new archive from its start, and a later resume uses the new response's headers.
- A `206` with any other `Content-Range` fails with `SerializationError`, and nothing from it is written. So does a `206` whose body runs past its `Content-Range`.
- A resume that fails itself (another status, a connection that can't be opened, the timeout) returns its own error. A body that breaks after the last resume allowed returns its `ConnectionFailedError`.

Each request has its own `mf_white_list_flat_file.http.get` span, and the broken one is logged as `ConnectionFailed` (1002). A resilience handler can't do this: its retries start the whole request again, while a broken body breaks after the handler has returned the response.

## Checking a NIP and account

Import a day into a hot store, then check pairs against it with `WhiteListFlatFileVerifier`. The verifier never calls the API and never downloads a day itself: a day the store doesn't have is a `WhiteListFlatFileDayNotFoundError` (a `NotFoundError`), and you import it first.

```csharp
using var store = new WhiteListFlatFileDiskStore();   // days in OpenUrzednik/MF.WhiteList.FlatFile/hot under local application data
using (var day = (await client.DownloadAsync(new DateTime(2026, 12, 13), cancellationToken)).EnsureSuccess())
    (await store.ImportAsync(day, cancellationToken)).EnsureSuccess();

var verifier = new WhiteListFlatFileVerifier(store);
var result = await verifier.CheckNipBankAccountAsync("1234563218", "61 1090 1014 0000 0712 1981 2874", new DateTime(2026, 12, 13), cancellationToken);
if (result.IsSuccess)
    Console.WriteLine($"{result.Value.FileDate:yyyy-MM-dd}: {result.Value.VatStatus?.ToString() ?? "not on the list"}, virtual account: {result.Value.VirtualAccount}");
```

- `CheckNipBankAccountAsync` looks up the pair's own hash first; only when that isn't found and the account's bank has masks of virtual accounts in the file does it look up the account through each mask (`VirtualAccount` is then `true`). `CheckNipAsync` checks a NIP alone.
- `VatStatus` is `Active` or `Exempt` for the list that holds the pair, and `null` when the file doesn't hold it. The result carries the file's day, never a hash.
- An invalid NIP (format or check digit) or an account that isn't 26 digits is a `ValidationError<string>` with the value masked, both at once, and the store isn't asked. The account's NRB check digits aren't checked, as in the ministry's specification: its own test accounts fail them but are on the list. A mistyped account isn't an error; it just isn't found (`VatStatus` is `null`).
- `WhiteListFlatFileDiskStore` keeps each day as its binary day file in one directory (`WhiteListFlatFileDiskStoreOptions.Directory`) and maps it into memory for lookups, so processes on one machine share the pages, or reads it with file reads (`WhiteListFlatFileDiskStoreOptions.ReadMethod`: `MemoryMapped`, and `RandomAccess`, which keeps the two prefix indexes in memory and reads one bucket of each list it searches; `null`, the default, maps; [Choosing a profile](#choosing-a-profile) says which profile picks which). The import takes the day's working file over by a rename, so disposing the day afterwards leaves the stored file alone. Dispose the store to unmap or close its days.
- The day's file reaches the disk (`FileStream.Flush(true)`, a flush to the disk) before the import renames it into place, so after a power loss a stored day doesn't miss data the operating system still held in its cache. The rename itself isn't flushed: .NET has no API for that (a flush of the directory on Linux and macOS), so a power loss or an operating system crash just after an import can lose the day, which the next refresh imports again. A work directory (`WhiteListFlatFileOptions.WorkDirectory`) on another volume than the store's makes the operating system copy the file instead of renaming it, and that copy isn't flushed: keep both on one volume, as the defaults are.
- The store's directory belongs to the app and to the processes that share it through a store. While the app runs, nothing else may write to, truncate or replace the files in it. The store itself never changes a stored file in place: it moves or copies the day into a hidden file that is already flushed, then renames it into place, and it deletes or renames a day's file, never edits it. To restore a day from a backup, import it, or replace the stored one with `ReplaceAsync`; don't copy over its file.
- If another process truncates a file the store has mapped (a `truncate` command, an editor, a restore that writes in place), the next read of a page past the new end crashes the app. On Linux (tested with .NET 10) the read faults (the kernel sends SIGBUS), and the runtime turns that into a fatal `AccessViolationException` that no `catch` handles: the process aborts with exit code 134. The operating system doesn't prevent it, because file locks on Linux and macOS are advisory, so the store's `FileShare.Read | FileShare.Delete` on the mapped file keeps no other process out. On Windows that share mode makes the operating system refuse other writers, but it lets them delete or rename the file. On Linux a file another process deletes or renames while it is mapped is harmless, since the mapping stays valid until the store unmaps it. A file rewritten in place doesn't crash the app, but lookups read whatever the file holds then.
- With `ReadMethod = RandomAccess` the store holds the file open instead of mapped, with the same sharing, so a truncation can't crash the app: the next lookup that reads past the new end throws an `EndOfStreamException` (an `IOException`). A file rewritten in place is read as it is then, except that a block is checked against the table the first time any lookup reads it, so a block that is already wrong then fails that lookup (`WhiteListFlatFileBlockDamagedError`); a block rewritten after that check isn't caught by later lookups. The two prefix indexes are the ones the store read when it opened the day; the opening checks their blocks too, and a block of an index that doesn't match fails only the lookups whose prefix lies in it. The first lookup that reads a block of a list also reads its table entry, and the lookups after it read the bucket alone.
- The disk store checks a stored file in parts. On the first `FindAsync` or `GetDayAsync` of its day in the process, it checks the header, the counts against the length, the XXH128 of the header and the block table, and the masks with their blocks, which takes a few milliseconds. Each lookup then checks the 4 KiB blocks it reads against their XXH3-64 in the table, the first time any lookup reads them. When the table doesn't match the header's checksum, the opening fails with a `WhiteListFlatFileChecksumMismatchError` (`XXH128`), and so do other bytes than zeros before the table (`WhiteListFlatFileHeaderInvalidError`, `padding`): the store never checks the whole file again. These checksums are unkeyed, so they show corruption (a failing disk, an interrupted copy, a bit flip), not a deliberate change: whoever can write the file can write matching checksums too. Lookups of other days don't wait for the opening, and later lookups of the day don't repeat it. The opening runs again when `GetDayAsync` finds that the file's length or last write time changed since the store mapped it; `FindAsync` on a day that is already mapped doesn't compare them. A file that changed on disk since its import (another process, a failing disk) fails the lookups that read a damaged block with a `WhiteListFlatFileBlockDamagedError`, and a damaged header, table or masks fail the day's lookups with the opening's error. A prefix index entry that doesn't fit its list although its block passed the check (a file written or rewritten with it, or changed after the check) fails the lookups that read it with a `WhiteListFlatFileHeaderInvalidError` (`activeIndex` or `exemptIndex`), and the store handles it as a damaged block. All three are logged as `StoredDayDamaged`, a damaged block once per block and a damaged index once per opened file. `WhiteListFlatFileDiskStoreOptions.DamagedDay` decides what happens to the file:
  - `Keep` (the default) leaves it in place. A damaged block or index entry fails only the lookups that read it; the day's other lookups and `GetDayAsync` still answer. A day whose opening failed returns the same error until the file's length or last write time changes. A good copy restored with the damaged file's length and last write time is checked again after `ImportAsync`, `ReplaceAsync` or `DeleteDayAsync` of the day, or after a restart. Only with `Keep` the store also raises `DayDamaged`, so the day can be replaced by a whole one ([A damaged hot day](#a-damaged-hot-day)).
  - `Remove` deletes the day, as `DeleteDayAsync` does, also for a single damaged block or index entry: the lookup that finds it returns the error, and the day is missing (`NotFoundError`) until you import it again.
  - `Quarantine` renames the file to a hidden `.damaged-yyyyMMdd-<guid>.bin` in the same directory, also for a single damaged block or index entry, and the day is missing as with `Remove`. The store never lists, reads or deletes these files: inspect them and delete them yourself.
  - When the file system refuses the delete or the rename of `Remove` or `Quarantine`, the lookup throws the `IOException` or `UnauthorizedAccessException`, and the file stays. The next lookup of the day tries only the rename again, without a second check or log entry.
- `WhiteListFlatFileMemoryStore` keeps the hashes on the managed heap (about 237 MB per day in December 2026). On .NET Framework a list longer than about 33 million hashes needs `gcAllowVeryLargeObjects`.
- Importing a day a store already has keeps the stored day and returns success: the ministry publishes one file per day, so it's the same day again. To store a day anew, use `RepairAsync` of the refresher or `ReplaceAsync` of the store ([A damaged hot day](#a-damaged-hot-day)).
- Both stores return a day they don't have as a `WhiteListFlatFileDayNotFoundError` (a `NotFoundError`, with the day), also from `DeleteDayAsync`: two processes sharing a directory can both delete a day, and the second one gets the error. The disk store lets an `IOException` or `UnauthorizedAccessException` of its directory propagate, after it cleans up: a failed import leaves the stored days as they were.

On .NET 10 and later, `WhiteListFlatFileDateOnlyExtensions` adds `DateOnly` overloads of both checks, of the download client's methods and of the refresher's (`IWhiteListFlatFileRefresher`, which `WhiteListFlatFileRefresher` implements so you can mock it).

## What a check proves

This section is the project's reading of the public sources listed under [Sources](#sources). It isn't legal advice: ask your tax adviser how these rules apply to you.

Point 8 of the ministry's [specification](https://www.gov.pl/attachment/768ee5d0-c177-4184-90dc-83b4a27353c6) says what the flat file confirms:

> Plik płaski umożliwia potwierdzenie wystąpienia danej pary: numeru NIP oraz numeru rachunku rozliczeniowego, imiennego rachunku w SKOK lub rachunku wirtualnego na Wykazie podatników VAT, aktualnych na dzień generowania pliku. W przypadku podmiotu nie posiadającego numeru rachunku rozliczeniowego, imiennego rachunku w SKOK lub rachunku wirtualnego plik płaski pozwala na zweryfikowanie występowania identyfikatora podatkowego NIP danego kontrahenta.

In English: the flat file makes it possible to confirm that a pair of a NIP and a settlement account, a named SKOK account or a virtual account is on the VAT taxpayers list as of the day the file was generated; for an entity without such an account, it lets you check that its NIP is on the list.

So a check answers one question: did the file of that day hold the pair (or the NIP), and on which list? The file holds only active and exempt taxpayers (point 12), with no names or addresses. `VatStatus` is `null` for every pair the file doesn't hold, and the result doesn't say why: the NIP isn't on the list, the account isn't assigned to it, or the account is mistyped.

Why the day matters: when a VAT taxpayer pays for a transaction between businesses worth more than 15,000 PLN to an account that isn't on the list on the day it orders the transfer, it becomes jointly liable for the supplier's VAT arrears in the part that falls to that supply (art. 117ba § 1 of the Tax Ordinance, with exceptions; the [White List README](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList/README.md#the-proof-of-a-check-requestid) has the details and the acts). The test is objective: was the account on the list on that day? The list answers for any day from 1 January of the fifth year back up to today (art. 96b ust. 2 of the VAT act), so the tax office can see the list as it was on the day you ordered the transfer for as long as that day is inside this window. A decision on your liability can come later (art. 118 § 1 of the Tax Ordinance), so keep your own copy of that day ([What to keep](#what-to-keep)). The ministry's [explanations of 20.12.2019](https://www.gov.pl/web/finanse/objasnienia-podatkowe-z-dnia-20-grudnia-2019-r-wykaz-podatnikow-vat) add that the payer, not its bank, checks the account and bears that liability; they don't mention the flat file. The CIT and PIT rule on tax costs no longer depends on the list for invoices issued from 01.01.2027: Dz.U. 2026 poz. 1371 rewrites art. 15d ust. 1 CIT and art. 22p ust. 1 PIT so that a cost is excluded only in the part in which a payment for a transaction under art. 19 Prawo przedsiębiorców was made without a payment account, and its art. 3 ust. 2 keeps the earlier wording of both articles for payments of invoices issued before 2027. Art. 117ba stays.

### No proof held by the ministry

The API answers each query with a `requestId`, which the ministry stores and which "may confirm" the check before the tax authorities. The flat file has nothing like it: you download a file, and the check runs on your machine. Neither the specification nor the flat-file page says what to keep as proof of a flat-file check. The ministry's [FAQ](https://www.gov.pl/web/kas/pytania-i-odpowiedzi) does (checked on 29.12.2026):

> Wartość skrótu wyliczana w celu weryfikacji kontrahenta jest zawsze taka sama, zaś plik płaski jest archiwizowany. Tak więc wiedząc kiedy został zlecony przelew, a także mając numer identyfikacji podatkowej oraz numer rachunku bankowego możemy ponownie policzyć wartość skrótu dla danej kombinacji i zweryfikować, czy taki skrót znajduje się w pliku płaskim zarchiwizowanym za dany dzień. Sam fakt sprawdzenia może być natomiast odnotowany w lokalnym systemie, który wykorzystuje do weryfikacji kontrahenta plik płaski.

In English: the hash is always the same and the flat file is archived, so with the day the transfer was ordered, the NIP and the account you can compute the hash again and check that the flat file archived for that day holds it; the check itself can be recorded in the local system that uses the flat file.

### What the result and the caches give you

- The result, `WhiteListFlatFileCheckResult`, carries the file's day (`FileDate`), the list that matched (`VatStatus`) and whether a mask of virtual accounts matched (`VirtualAccount`). It carries no hash: anyone can compute the hash from the date, the NIP and the account, so on its own it proves nothing.
- The cold cache keeps a copy of each day's file, by default for the last 30 days, as the ministry does, so you can repeat a check later against the same day, as the FAQ describes. A faithful copy serves that as well as the ministry's original: the binary day file holds the same hashes as the `.7z`.
- The default format, the binary day file, is derived data. The library checks it against its own checksums (XXH128 of the header and the block table, XXH3-64 of each 4 KiB block), and it can't be checked against the ministry's `.sha512sum` again. These checksums are unkeyed: they show corruption (a failing disk, a broken copy), not who wrote the file.
- The ministry's `.7z` can be checked against its `.sha512sum` at any time. That checksum lies inside the same unsigned archive, so it also shows only that the file is intact, not that it came from the ministry. An app that wants the ministry's checkable original anyway keeps it: in the cold cache itself with `WhiteListFlatFileMinistryArchiveFormat` ([The cold cache](#the-cold-cache-archives-of-past-days)), or next to the binary day files in a second store ([The ministry's originals](#the-ministrys-originals)).

### What to keep

- A faithful copy of the file of the day you ordered each transfer, the day you check against: art. 117ba asks about that day, and the FAQ's procedure checks the hash against the file archived for it. Keep it until a decision on your liability can no longer be issued: 5 years from the end of the calendar year in which the supplier's tax arrears arose (art. 118 § 1 of the Tax Ordinance). The arrears can arise in a later year than the transfer, so the period can end more than 5 years after it. The ministry serves its files for 30 days (point 14), and the cold cache keeps 30 days by default. Raise `WhiteListFlatFileOptions.MaxArchiveDays`, or copy those days to an archive store of your own; [Costs](#costs) gives the disk space.
- Your own record of each check: when you ran it, the NIP and account you checked, and the result's `FileDate`, `VatStatus` and `VirtualAccount`. The library keeps no such record, and it logs no NIP, account or hash. The record has no checksum of the day file: the library exposes none, since its check of a day file's integrity is internal (the copy in the cold cache is checked again on each restore).
- The bank's confirmation of the day you ordered the transfer, since art. 117ba asks about that day.

Keep a negative result too. The FAQ says a negative check should also be kept as evidence and, depending on why you checked, followed by a request to the head of the tax office for confirmation of the counterparty's VAT status, or by a notification of a payment to an account that isn't on the list.

### When to use the API instead

Use [OpenUrzednik.MF.WhiteList](https://www.nuget.org/packages/OpenUrzednik.MF.WhiteList), the API client, when:

- a payment matters enough that you want a record the ministry holds, the API's `requestId`;
- you check a few pairs a day: a few queries within the API's [daily limit](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList/README.md#api-limits-and-quota) cost less than a daily download of about 250 MB, its work space and the caches ([Costs](#costs));
- you need the subject's data (name, status, its accounts), which the flat file doesn't hold.

The flat file suits bulk checks: once the day is in the hot store, a check takes milliseconds, counts against no limit, and sends nothing about your counterparties to the ministry.

## Keeping days up to date

`WhiteListFlatFileRefresher` brings a day into the hot store and keeps the cold cache, the archive store, within its limits. Each call is one attempt: scheduling it and retrying belong to you, or, once it ships, to the hosting package ([With dependency injection or a host](#with-dependency-injection-or-a-host)).

### Without dependency injection or a host

```csharp
using OpenUrzednik.MF.WhiteList.FlatFile;

var options = new WhiteListFlatFileOptions();                 // the defaults: 2 days hot, 30 days of archives
var client = new WhiteListFlatFileDownloadClient(httpClient, options);
using var store = new WhiteListFlatFileDiskStore();           // the hot store: OpenUrzednik/MF.WhiteList.FlatFile/hot under local application data
var archiveStore = new WhiteListFlatFileDiskArchiveStore();   // the cold cache: OpenUrzednik/MF.WhiteList.FlatFile/cold
var refresher = new WhiteListFlatFileRefresher(client, store, archiveStore, options: options);
var verifier = new WhiteListFlatFileVerifier(store, options);

// Once a day, after midnight (Warsaw time): today's day into the hot store, its archive into the cold cache.
var refresh = await refresher.RefreshAsync(cancellationToken);
if (refresh.IsSuccess)
    Console.WriteLine($"{refresh.Value.Day.Date:yyyy-MM-dd} from {refresh.Value.Source}; {refresh.Value.DeletedDays.Count} hot days deleted");
else
    Console.WriteLine(refresh.Errors[0].Message); // try again later: the stores keep what they had

// An audit of a past day: restore it from the cold cache, then check against that date.
var auditDay = new DateTime(2026, 12, 4);
var restore = await refresher.RestoreAsync(auditDay, cancellationToken);
if (restore.IsSuccess)
{
    var check = await verifier.CheckNipBankAccountAsync("1234563218", "61 1090 1014 0000 0712 1981 2874", auditDay, cancellationToken);
    // Record the check: the time, the NIP and account, check.Value.FileDate, VatStatus and VirtualAccount.
}
```

- `RefreshAsync()` refreshes today (the Warsaw date), and `RefreshAsync(date)` the day you give it. When the hot store has the day, there is nothing to import. Otherwise the refresher restores the day from the cold cache when it has the day's archive, or downloads it, saves its archive to the cold cache and imports it. Then it applies the retention policy to the hot store, and `MaxArchiveDays` (and `MaxMinistryArchiveDays`) to the archive stores, oldest day first, never the day it just saved.
- `RestoreAsync(date)` brings a past day back from the cold cache. It downloads nothing, except to replace a damaged archive ([Damaged archives](#damaged-archives)). A day the cold cache doesn't have is a `NotFoundError` (`WhiteListFlatFileArchiveNotFoundError` from the disk archive store). A check never restores a day by itself: restore it, then call the verifier with that date.
- On .NET 10 and later, `WhiteListFlatFileDateOnlyExtensions` adds `DateOnly` overloads of these methods and of `RepairAsync`, on `IWhiteListFlatFileRefresher`.
- Both return a `WhiteListFlatFileRefreshResult`: `Day`, the day's info in the hot store; `Source`, where the day came from (`HotStore`, `Archive`, `Download`, `PreviousArchive` or `MinistryArchive`); `DeletedDays`, the hot days the retention policy deleted, in the order it chose them; `ReplacedDamagedArchive`, `true` when a checked download or the ministry's original replaced a damaged archive (`Source` is then `Download` or `MinistryArchive`); and `DamagedBlockCount`, the number of damaged blocks a day imported from a damaged archive has (0 for a day checked in full; [Damaged archives](#damaged-archives)).
- A failure returns the first error and keeps what the stores had: a `WhiteListFlatFileNotPublishedError` before the day is published, a `WhiteListFlatFileRateLimitExceededError`, an `IntegrityCheckFailedError` of a damaged file, or a store's error. A delete that fails after a successful import doesn't undo the import. A full disk or a missing permission throws an `IOException` or `UnauthorizedAccessException`, and a retention policy that returns `null` throws an `InvalidOperationException`.
- The refresher is thread-safe, but two refreshes of one day at once both download it. Run one refresh at a time per machine, or per set of shared directories, so the same archive isn't downloaded twice against the download limit.

### When to refresh

The ministry generates a day's archive the evening before and publishes it after midnight, Warsaw time. The specification says every day after 00:01 (point 2), and the flat-file page still says about 07:00 at first. Refresh after midnight, and try again later after a `WhiteListFlatFileNotPublishedError`.

Downloads "may be limited", and a block is lifted about midnight (point 7). The ministry publishes no thresholds. After a `WhiteListFlatFileRateLimitExceededError`, wait for its `RetryAfter` (the server's `Retry-After`, or else the time until midnight in Warsaw) instead of retrying at once ([Timeouts and resilience](#timeouts-and-resilience)). The cold cache saves downloads: a day the hot store lost (the memory store's days after a restart, a day you deleted) comes back from the cold cache without a request.

### The hot store and retention

- The retention policy decides which hot days go after each refresh and restore. The default, `WhiteListFlatFileNewestDaysRetentionPolicy`, trims only when a new newest day arrives, and then keeps the `WhiteListFlatFileOptions.MaxStoreDays` newest days (default 2, at least 1): today and yesterday. A restored older day, or a refresh with nothing to import, deletes nothing, so restored days stay until the next new day arrives. With a hot store of 11.12 and 10.12, `RestoreAsync` of 07.12 adds 07.12, and the refresh of 12.12 leaves 12.12 and 11.12.
- A refresh in another process that shares a disk store can drop a restored day before your audit's checks finish. The verifier then returns a `WhiteListFlatFileDayNotFoundError`: restore the day again.
- For other needs (cap the restored days, keep month ends), implement `IWhiteListFlatFileRetentionPolicy` and pass it as the refresher's `retentionPolicy`. `SelectDaysToDelete` gets the days the hot store lists after the import, the day just imported (`null` when nothing was imported) and the reason (`Refresh` or `Restore`). It runs synchronously, without I/O; the refresher deletes only the returned days that the hot store lists and that aren't the day just imported, rejects `null` with an `InvalidOperationException`, and lets an exception of the policy propagate after the import.
- `WhiteListFlatFileMemoryStore` can be the hot store instead of the disk store: about 237 MB of the process's managed heap per day, in each process, and its days are gone after a restart. The next refresh then restores today's day from the cold cache: opening the default binary day file took 0.44 s on .NET 10 in the [run of 27.12.2026](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-27-overnight/README.md#446-restore-from-the-cold-cache), and copying the lists into the arrays 157 ms in [#362's run](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-14-flat-file-storage/README.md#import-question-1-question-2).

### The cold cache: archives of past days

- `WhiteListFlatFileDiskArchiveStore` keeps one file per day, `yyyyMMdd.archive`, and after a replace the day's previous archive, `yyyyMMdd.previous`. Its directory is `OpenUrzednik/MF.WhiteList.FlatFile/cold` under the user's local application data, or `WhiteListFlatFileDiskArchiveStoreOptions.Directory`.
- `WhiteListFlatFileOptions.MaxArchiveDays` (default 30, the ministry's 30 days) limits the number of days; raise it to keep days longer than the ministry does. 0 switches the cold cache off: then the refresher's `archiveStore` may be `null`, a refresh downloads every day it doesn't have hot, and `RestoreAsync` without an archive store throws an `InvalidOperationException`; a restore and a repair still read an archive store you give it. `WhiteListFlatFileDiskArchiveStoreOptions.MaxTotalBytes` (default none, at least 1 GB) limits the bytes: after each save the store deletes the oldest days until the rest fit, never the day it just saved, and a day's previous archive counts with its day.
- The refresher's `archiveFormat` decides what the cold cache keeps. The default, `WhiteListFlatFileBinaryArchiveFormat`, keeps the binary day file: 237.3 MB against 249.7 MB for the `.7z` on 14.12.2026 ([#362's run](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-14-flat-file-storage/README.md)), and a restore opens it in 0.44 s instead of 14.2 s on .NET 10, and 0.69 s (the median) instead of 19.8 s on .NET Framework ([run of 27.12.2026](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-27-overnight/README.md#446-restore-from-the-cold-cache)). Those two come from one run, so they compare like for like. The `.7z` path has got faster since: it took 12.25 s on .NET 10 and 16.66 s on .NET Framework with one stream in [#487's run](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-28-pipelined-refresh/README.md) of 28.12.2026, on later code (#569's block writer among it), and that run didn't measure the binary day file.
- **For the ministry's checkable original, choose `WhiteListFlatFileMinistryArchiveFormat`:** the cold cache then keeps the `.7z` as downloaded, which can be checked against its `.sha512sum` again, at the cost of the slower restore above and about 487 MB of work space per restore instead of 237 MB ([ADR-0027](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/adr/0027-white-list-flat-file-storage-and-lookup.md), from #362's run). To keep the fast restores and the originals, add a second store instead ([below](#the-ministrys-originals)). Each built-in format reads the other's archives, so you can switch formats at any time.
- A format of your own (encryption, another container) implements `IWhiteListFlatFileArchiveFormat`. Its decode returns one of the two built-in contents, so the download client still checks every restored day.

### The ministry's originals

The refresher can keep the ministry's `.7z` of each day it downloads in a second archive store, its `ministryArchiveStore`, unchanged, next to the binary day files of the cold cache:

```csharp
var archiveStore = new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = "/srv/payments/flat-file/cold" });
var originals = new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = "/srv/payments/flat-file/originals" });
var refresher = new WhiteListFlatFileRefresher(client, store, archiveStore, ministryArchiveStore: originals, options: options);
```

- Give it a directory of its own: the refresher throws an `ArgumentException` for the cold cache's own store or for two `WhiteListFlatFileDiskArchiveStore`s of one directory, and a store built without options uses the cold cache's default directory.
- `WhiteListFlatFileOptions.MaxMinistryArchiveDays` (default 30, at least 1) limits its days, oldest first.
- The refresher saves the original before the cold cache and the hot store change, so a failed save fails the refresh and the next refresh downloads the day again: the originals miss no day the cold cache has. Restores read the cold cache; the refresher reads this store only for a day whose archive in the cold cache fails its check and that neither a download nor its previous archive restores ([Damaged archives](#damaged-archives)), and restoring from an original doesn't write it.
- The originals take about 250 MB per day more (249.7 MB on 14.12.2026).

### Damaged archives

A stored archive is damaged when its format doesn't recognize it (a `SerializationError`) or the download client's check of it fails (an `IntegrityCheckFailedError`). `WhiteListFlatFileOptions.DamagedArchive` decides what a refresh, a restore or a repair does then:

- `Redownload` (the default) downloads the day again and checks it. The download replaces the damaged archive, which the store keeps as the day's previous archive, and the day is imported from the download (`ReplacedDamagedArchive` is `true`). When the download fails (the ministry keeps 30 days, and its server can fail), the stored archive stays, and the day's previous archive is restored if it passes its check; without one, and without the original below, the call returns the damaged archive's error followed by the download's errors (and the others below). The next refresh tries again.
- `KeepPrevious` downloads nothing: it restores the day's previous archive if it passes its check, or else the original below, or returns the damaged archive's errors.

With a ministry archive store ([The ministry's originals](#the-ministrys-originals)), a day that neither the download nor the previous archive restores comes from its original `.7z` there, checked in full as a download is, whatever its date (#628). With `Redownload` the original's encoding replaces the damaged archive, as a download's would (`ReplacedDamagedArchive` is `true`, and a previous archive that failed goes); with `KeepPrevious` no archive store changes. `Source` is then `MinistryArchive`. Opening the original costs what restoring a `.7z` from the cold cache costs (the time and work space [above](#the-cold-cache-archives-of-past-days)), since both go through `OpenArchiveAsync`, and only on a path where the cold cache's archives already failed. When the store doesn't have the day, the step is skipped; when it fails or the original fails its check, its errors follow the others. An `IOException` or `UnauthorizedAccessException` of the local file system while the original is opened or decoded propagates, as from the other steps ([Keeping days up to date](#keeping-days-up-to-date)), so the call ends there, without the last resort below.

Nothing is deleted before a checked replacement is in place. A replaced archive and a restore from the previous archive or the original are logged as `ArchiveDamaged` (2006), and the result's `Source` says where the day came from. Past the ministry's 30 days a download can't replace a damaged archive, so an app that keeps days for years keeps a backup of the cold cache's directory too.

A day more than 30 days back in Warsaw, which the ministry no longer keeps, has a last resort when the above doesn't replace the damaged archive: there is no previous archive, or it can't be opened or fails its check too, and no original restores the day (#553). The binary day file keeps a checksum of each 4 KiB block, so when the day's archive is the library's binary day file and only blocks of its two lists and prefix indexes are damaged, the day is imported with those blocks; the archive is tried first, then the previous archive if its own check failed on a block too. When that second read finds no damaged block, the day passed the full check and is restored as usual (from the previous archive, logged as `ArchiveDamaged`). No archive is changed. Only the built-in hot stores take such a day:

- The memory store leaves out the hashes of the damaged blocks. A lookup of a hash that was among them, or of a missing hash that would lie among them, returns `WhiteListFlatFileBlockDamagedError` with the offset of the first damaged block of that stretch.
- The disk store with `DamagedDay` = `Keep` (the default) stores the file as it is, and its per-block checks fail the lookups that read a damaged block, as for a block damaged on disk later. With `Remove` or `Quarantine` it doesn't take such a day (a lookup would remove it again, and each refresh would import it again), so the refresher doesn't try: when either archive failed on a block, a masks block included, the call returns a `WhiteListFlatFileBlockDamagedError` that says so, followed by the errors above, without reading the archive again. A failure that a second read wouldn't find is refused too; the next refresh's check recovers from it.

The other lookups answer from the day, and `GetDayAsync` returns its info. The result's `DamagedBlockCount` is the number of damaged blocks, and the import is logged as `DamagedDayImported` (2011). The ministry's `.7z`, a damaged header, block table or masks, a day 30 days back or less, and another hot store keep the errors above, behind the disk store's refusal when a block failed.

### A damaged hot day

The disk store checks a stored day as lookups read it, and `WhiteListFlatFileDiskStoreOptions.DamagedDay` decides what happens to a damaged file ([Checking a NIP and account](#checking-a-nip-and-account)). With `Remove` or `Quarantine` the store takes the day out, and the next `RefreshAsync(date)` imports it again.

With the default, `Keep`, the day stays, and as long as it opens it answers from its undamaged parts. A refresh doesn't help then: it finds the day in the hot store and imports nothing, or returns the opening's error. `RepairAsync(date)` replaces the day instead, and the disk store's `DayDamaged` event says when. The [hosting package](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.Hosting/README.md#repairing-damaged-days) connects the two; without it, queue the reported days and repair them one at a time:

```csharp
var damagedDays = Channel.CreateUnbounded<DateTime>();
store.DayDamaged += (_, e) => damagedDays.Writer.TryWrite(e.Day); // on the lookup's thread: only queue the day

await foreach (var damagedDay in damagedDays.Reader.ReadAllAsync(cancellationToken))
{
    var repair = await refresher.RepairAsync(damagedDay, cancellationToken);
    if (repair.IsFailure)
        Console.WriteLine($"{damagedDay:yyyy-MM-dd} isn't repaired: {repair.Errors[0].Message}"); // try again later
}
```

The report:

- `DayDamaged` (`IWhiteListFlatFileDamageSource`) is raised with the day and the error, right after the `StoredDayDamaged` log entry and as often: once per damaged block, and once per opened file for a damaged index or a failed opening. A second report of a day you have just repaired costs one more repair, nothing else.
- The event is raised during the lookup that found the damage, which then returns its error as before. An exception of your handler propagates to that lookup.
- A process hears only of the damage its own store instance finds. With `Remove` or `Quarantine` the event isn't raised, and the memory store doesn't have it, since it checks no stored days.

The repair:

- It gets a whole day as a refresh does: from the cold cache when that has the day's archive (also with `MaxArchiveDays` = 0, when the refresher has an archive store), or else by a download. A damaged archive is handled as in [Damaged archives](#damaged-archives), up to the ministry's original, but without the last resort: a day with damaged blocks never replaces the stored one.
- Until the new day is ready, the hot store answers from the old one. Then the store replaces it in one swap (`IWhiteListFlatFileReplaceableStore.ReplaceAsync`, which both built-in stores have), and a lookup already running finishes on the old day.
- On Windows the swap takes two renames when the day's file is open (in the package's `netstandard2.0` build always), so a lookup that opens the day between them finds no day (`NotFoundError`).
- From a hot store of your own without `IWhiteListFlatFileReplaceableStore`, the repair deletes the day and imports the new one. The day is missing in between, and stays missing when that import fails; `RefreshAsync` or `RestoreAsync` brings it back.
- It replaces the day whether or not it is damaged, and applies neither the retention policy nor the archives' limits. A day the hot store doesn't have is a `NotFoundError`. Any other failure keeps the stored day, with two exceptions: the import after a delete in the previous point, and a swap in two renames whose second rename fails when the old file can't be put back either. The day is then missing until `RefreshAsync` or `RestoreAsync` brings it back.
- It returns the same `WhiteListFlatFileRefreshResult` as a refresh, with no deleted days.

### With dependency injection or a host

- The dependency injection package, `OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection` ([#360](https://github.com/milten89/OpenUrzednik.NET/issues/360), not published yet), registers the verifier, the download client, the refresher and the disk stores in one line; its [README](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection/README.md) covers the resilience handler and replacing a store.
- The hosting package, `OpenUrzednik.MF.WhiteList.FlatFile.Hosting` ([#361](https://github.com/milten89/OpenUrzednik.NET/issues/361), not published yet), runs the refresh every day as a hosted service, retries a day not published yet and repairs the days the disk store reports as damaged; see its [README](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.Hosting/README.md).

Both links work once the packages are released. An app without a host (a cron job, a function) calls `RefreshAsync` itself, as above.

## Costs

The measurements are of the real day of 14.12.2026 on one machine (Windows, AMD Ryzen AI 9 HX 370 with AVX-512, 24 logical processors), from the runs each line links, unless a line says otherwise.

**Disk**, with the defaults (the disk stores, 2 days hot, 30 days of archives):

| What | Size | Where |
|---|---:|---|
| Work space while a day is prepared | about 0.5 GB: the archive (249.7 MB) and the working file (237.3 MB) | `WorkDirectory` ([Work directory and disk space](#work-directory-and-disk-space)) |
| Hot store | 237.3 MB per day: about 0.5 GB for today and yesterday, plus each restored day until the next new day | `hot` |
| Cold cache, binary day file | 237.3 MB per day: about 7.1 GB for 30 days, plus a previous archive after a replace | `cold` |
| The ministry's originals, if kept | 249.7 MB per day: about 7.5 GB for 30 days | a directory of their own |

The sizes are those of 14.12.2026 ([#362's run](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-14-flat-file-storage/README.md)); the totals multiply them, and ADR-0027 plans 250 MB per day as the lists grow. Each year of binary day files kept for evidence takes about 87 GB (365 days of 237.3 MB, inferred the same way); [What to keep](#what-to-keep) says how many years.

**Memory:** the disk store maps the day file. #464's prototype of it used about 50 MB of private memory and about 300 MB of working set, mostly the day file's pages, which processes on one machine share ([Choosing a profile](#choosing-a-profile)); no run has measured the package's store this way yet. The memory store takes about 237 MB of managed heap per day in each process.

**Time:**

- A check of a NIP alone, or of a pair the list holds: one hash chain, 2.07 ms on .NET 10 and 2.49 ms on .NET Framework ([run of 27.12.2026](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-27-overnight/README.md#477-hash-chain)), and a lookup of about 0.3 µs in the disk store (276 to 321 ns on .NET 10, [the same run](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-27-overnight/README.md#481-interpolation-search-542)).
- A check that doesn't find the account at the bank with the most masks (23): 24 chains, 13.44 ms on .NET 10 with AVX-512 and 61.94 ms on .NET Framework on one thread, the `Balanced` and `Memory` profiles ([the same run](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-27-overnight/README.md#478-multi-buffer-sha-512-545)); a CPU with AVX2 only wasn't measured. `Speed` spreads them over the cores; the table of whole checks in [Choosing a profile](#choosing-a-profile) comes from #464's run of 22.12.2026, on prototypes that hashed all 24 chains in one batch, while the package hashes the account's own chain first and the 23 candidates after a miss (13.44 ms against 11.84 ms for the all-in-one prototype on one thread, [run of 27.12.2026](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-27-overnight/README.md#478-multi-buffer-sha-512-545)); #464's run (22.12) was on a night when the machine ran 9 to 12 % faster than on 27.12 on unchanged code ([the run of 27.12.2026](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-27-overnight/README.md#reading-the-comparisons)).
- A refresh that downloads: turning the `.7z` into a checked day file takes 11.96 to 12.25 s on .NET 10 and 15.95 to 16.66 s on .NET Framework, by profile ([#487's run](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-28-pipelined-refresh/README.md), [Choosing a profile](#choosing-a-profile)); the download comes on top. A restore from the cold cache opens the binary day file in 0.44 s on .NET 10 ([above](#the-cold-cache-archives-of-past-days)).

**Download:** one archive per day, 249,242,039 bytes on 29.12.2026 ([Resuming a broken download](#resuming-a-broken-download)); the client accepts at most 1 GiB.

## Choosing a profile

`WhiteListFlatFileOptions.Profile` picks one of three performance profiles. A profile is a preset of the few options where speed costs memory or threads; every other step runs the same code in every profile. [ADR-0027](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/adr/0027-white-list-flat-file-storage-and-lookup.md) records the decision (**Performance profiles**), and [#464's run](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-22-flat-file-alternatives/README.md#proposed-profiles) has every measurement.

```csharp
var options = new WhiteListFlatFileOptions { Profile = WhiteListFlatFileProfile.Speed };
var verifier = new WhiteListFlatFileVerifier(store, options);
var client = new WhiteListFlatFileDownloadClient(httpClient, options); // the profile's decode of each archive applies here
```

### The three profiles

| Profile | For | A check's mask candidates | Disk store | Check of a day file | Decode of an archive (every refresh) |
|---|---|---|---|---|---|
| `Balanced` (the default) | A server that runs many checks at once | On the calling thread | Maps the day file | Structural checks on a second thread | One stream |
| `Memory` | A small container or a low memory limit | On the calling thread | Reads the day file with file reads (`RandomAccess`, the prefix indexes in memory) when the dependency injection package builds the store; a store you build yourself needs `ReadMethod` set, as [below](#options-a-profile-sets) says | One thread | One stream |
| `Speed` | An app that waits on one check at a time | Spread over the cores | Maps the day file | Structural checks on a second thread | A pipeline: a thread of its own decompresses while the calling flow decodes the JSON and writes the day file; one stream with fewer than 3 logical processors |

Resource use, which differs between the profiles in the threads, the private memory of a refresh and the working set; the disk is the same in every profile:

- **Threads:** the check of a day file the download client opens, decodes or refreshes (every refresh) runs its structural checks (the order of both lists, both prefix indexes, the masks) on a thread-pool thread while the calling thread computes the blocks' checksums, with `Balanced` and `Speed` on a machine with at least 3 logical processors; `Memory`, and a machine with fewer processors, check on the calling thread. That second thread runs for the length of the check only, and it costs a second read buffer and a task (+0.4 MB allocated per check on .NET 10 and .NET Framework, measured on the real day of 14.12.2026). Besides that, `Balanced` and `Memory` start no thread of their own for a lookup or a check. `Speed` runs a check's mask candidates on up to one thread-pool thread per logical processor, the calling thread among them, and at most one thread per four candidates (per candidate where the CPU has no AVX2, and on the `netstandard2.0` build: .NET Framework, .NET 8 and .NET 9). On a machine with at least three logical processors `Speed` also decodes each archive of a refresh through a pipeline with one thread of its own for the length of the refresh's decode (`DecodeMethod`, [below](#options-a-profile-sets)); with fewer cores it decodes on one stream, as the other profiles do.
- **Private memory:** about 50 MB with the disk store, and 8 MiB more (eight 1 MiB buffers) while `Speed`'s pipeline decodes an archive, which puts a refresh's peak working set about 8.4 MB higher on .NET 10 and .NET Framework (the figures follow the table of checks below).
- **Working set:** about 300 MB with `Balanced` and `Speed`, mostly the mapped day file's pages, which processes on one machine share and the operating system takes back under memory pressure; about 73 MB with `Memory`, which maps nothing (.NET 10, Windows; measured in #464 on a prototype of the same design, not on the library's store; the prefix indexes add 512 KiB).
- **Disk:** about 237 MB per stored day, and about 0.5 GB more while a day is prepared ([Work directory and disk space](#work-directory-and-disk-space)).

Whole checks of an account at the bank with the most masks (24 chains, then their lookups), on the real day of 14.12.2026 (Windows, 24 logical processors with AVX-512). These are #464's prototype figures, from its run of 22.12.2026: the prototypes hashed all 24 chains in one batch, while the package hashes the account's own chain first and the 23 candidates only after a miss, which took 13.44 ms against the prototype's 11.84 ms for the chains alone on one thread on .NET 10 ([run of 27.12.2026](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-27-overnight/README.md#478-multi-buffer-sha-512-545)); no run has measured the package's whole checks per profile yet:

| Profile | One check at a time, .NET 10 | Every core busy, .NET 10 | One check at a time, .NET Framework | Every core busy, .NET Framework |
|---|---:|---:|---:|---:|
| `Balanced` | 10.4 ms | 853 checks/s | 53.5 ms | 141 checks/s |
| `Memory` | 10.2 ms (a tie) | 860 checks/s (a tie) | as `Balanced` | as `Balanced` |
| `Speed` | 3.8 ms (2.7 times as fast) | 667 checks/s (22 % fewer) | 8.5 ms (6.3 times as fast) | 142 checks/s (the same) |

Only a check that misses the account's own hash at a bank with masks computes candidates, so a check of a NIP alone, or of a pair the list holds, takes the same time in every profile: one hash chain, 2.07 ms on .NET 10 and 2.49 ms on .NET Framework in the [run of 27.12.2026](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-27-overnight/README.md#477-hash-chain), and one lookup. A refresh decodes the archive on one stream with `Balanced` and `Memory`: about 12 s, at a peak working set of about 115 MB. `Speed` decodes it through the pipeline: on the real day of 14.12.2026 (Windows, 24 logical processors) a refresh took 11.96 s instead of 12.25 s on .NET 10 (2.4 % less) and 15.95 s instead of 16.66 s on .NET Framework (4.3 % less), at a peak working set about 8.4 MB higher (126.5 MB instead of 118.1 MB on .NET 10, 120.0 MB instead of 111.5 MB on .NET Framework; [#487's run](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-28-pipelined-refresh/README.md), which didn't measure .NET 8). The LZMA decode is most of a refresh's time either way (10.9 of 12.2 s on .NET 10 in #464's run), so the pipeline overlaps the rest with it and can't make a refresh faster than that.

### Options a profile sets

An option you set on its own wins over the profile's default:

```csharp
var options = new WhiteListFlatFileOptions
{
    Profile = WhiteListFlatFileProfile.Speed,
    MaxMaskCandidateThreads = 4, // at most four threads per check instead of every logical processor
    DecodeMethod = WhiteListFlatFileDecodeMethod.SingleStream, // decode each archive on one stream, whatever the profile says
    ValidatorSecondThread = false, // check a day file on one thread, whatever the profile says
};
var storeOptions = new WhiteListFlatFileDiskStoreOptions
{
    ReadMethod = WhiteListFlatFileReadMethod.RandomAccess, // file reads, whatever the profile says
};
```

The disk store takes no `WhiteListFlatFileOptions`, so it doesn't see the profile: built with `new`, its `ReadMethod` is `null` (it maps the day file) unless you set it, so with `Profile = Memory` set `ReadMethod = RandomAccess` yourself. The [dependency injection package](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection/README.md) applies the profile when it builds the store: a `ReadMethod` left `null` becomes `RandomAccess` with `Memory` and `MemoryMapped` with the others, and one you set through its `UseOpenUrzednikMFWhiteListFlatFileStore` wins.

| Option | `Balanced` | `Memory` | `Speed` | What it changes |
|---|---|---|---|---|
| `WhiteListFlatFileDiskStoreOptions.ReadMethod` | `MemoryMapped` | `RandomAccess` | `MemoryMapped` | How a lookup reads the day file. `MemoryMapped` maps it: a lookup reads the pages through the mapping and takes 0.3 to 0.4 µs for a hit or a miss and about 9 µs for the 24 candidates of a virtual account (.NET 10, Windows; .NET Framework: 0.35 to 0.7 µs and 16 µs), and the pages are the working set. `RandomAccess` reads the two prefix indexes into memory (512 KiB) when it opens a day, then one bucket of each list a lookup searches (about 3 KB in today's active list) with one positioned read, and maps nothing: a hit in the active list takes 3 to 5 µs, a hit in the exempt list or a miss 6 to 10 µs (it reads both lists), and the 24 candidates 0.2 ms (.NET Framework: 4.5, 8 to 9 µs and 0.19 ms). A lookup allocates the same either way (a pooled buffer holds the bucket, and the check of a block adds nothing); `RandomAccess` holds one open file per stored day, and the process's working set falls from about 300 MB to about 73 MB (measured in #464 on a prototype of this design). A whole check takes about 10.2 to 10.4 ms with either, since the lookups are 1 to 4 % of it. |
| `ValidatorSecondThread` | `true`, `false` with fewer than 3 logical processors | `false` | `true`, `false` with fewer than 3 logical processors | Where the structural checks of a binary day file run, whenever the download client checks one (`DownloadAsync`, `OpenArchiveAsync` and `OpenBinaryAsync`, so every refresh). `true` runs them on a thread-pool thread while the calling thread computes the block checksums and the next part of the file is read, so the two halves of the check overlap. On the real day of 14.12.2026 the full check took 83.5 ms ±5.7 against 109.3 ms ±3.3 on .NET Framework (−24 %); on .NET 10 it took 51.3 ms ±1.6 against 53.4 ms ±1.2, no difference at that precision, since the block checksums are the long half there. It costs a thread-pool thread for the check and a second read buffer (+0.4 MB allocated per check); the checks find the same errors on both paths. The second thread needs a free core to pay off, so with fewer than 3 logical processors (`Environment.ProcessorCount`) the profiles check on one thread unless you set the option yourself. The sort check itself, in every profile, compares each hash as eight `ulong`s: 5.7 ms against 8.8 ms with the earlier scanner (`SequenceCompareTo` and a copy of each hash) over the day's 3.3 million active hashes on .NET 10, and 27.3 ms against 35.3 ms on .NET Framework. |
| `MaxMaskCandidateThreads` | 1 | 1 | `Environment.ProcessorCount` | The most threads one check's mask candidates run on. More threads cut one check's latency: the 24 chains take 3.60 ms over 24 cores against 10.26 ms on one thread (.NET 10; 7.65 ms against 52.45 ms on .NET Framework). But each check splits and joins its work, and runs four vector lanes per thread instead of eight (on a CPU with AVX-512), so with every core busy a server does about 20 to 25 % fewer checks per second. Memory: a few kilobytes per check either way. |
| `WhiteListFlatFileOptions.DecodeMethod` | `SingleStream` | `SingleStream` | `Pipelined` on a machine with at least three logical processors (`Environment.ProcessorCount`), else `SingleStream`; a value you set is used on any machine | How the download client decodes the ministry's `.7z` archive into the binary day file in `DownloadAsync` and `OpenArchiveAsync`, so in every refresh (the same day file either way, and the same errors, except that for an archive damaged inside its compressed data either method may report the JSON's error where the other reports the archive's, both a `SerializationError`: their reads differ, 1 MiB blocks against the decoder's 256 KiB). The client reads it from the options given to its constructor, so pass it the same options as the verifier. `SingleStream` decompresses, decodes the JSON, hashes it and writes the file one block after the other on the calling flow. `Pipelined` starts a thread of its own that decompresses the archive into 1 MiB blocks, at most eight in flight (8 MiB more memory), while the calling flow decodes the JSON and writes the file, so the refresh takes about as long as the slower of the two instead of their sum: 2.4 % less on .NET 10 and 4.3 % less on .NET Framework, for about 8.4 MB more peak working set ([#487's run](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/benchmarks/2026-12-28-pipelined-refresh/README.md), the real day of 14.12.2026). The JSON's SHA-512 stays on the calling flow: a thread of its own for it was 1.4 % faster on both runtimes in that run, under the 2 % an extra thread had to gain, so the package doesn't start one. The calling flow's thread waits while the pipeline's thread decompresses, as it does when it decompresses itself. A refresh that fails or is cancelled stops the pipeline's thread before it returns, with no partial file left. |

### Containers

On Linux a container's memory limit (cgroup v2) counts the mapped day file's page cache. With a limit that can't hold the 237 MB day file next to the process, below about 320 MB, lookups through the mapping lose most of their speed (about 30 thousand per second at 256 MiB, against 2.2 million without a limit), and at 128 MiB or less they don't finish. `Balanced` and `Speed` map the day file, so give such a container at least about 320 MB. `Memory` reads the file instead and keeps working under a small limit (3 to 5 thousand lookups per second at 128 MiB or less, in the prototype's run). A refresh needs a limit of at least 128 MiB with every profile; it fails at 64 MiB. Windows keeps the mapping usable under a limit (about 700 thousand lookups per second at 64 MiB).

### Cold cache

On Linux the first lookup in a day file opened with a cold page cache takes about 9 ms with the mapping, and p99 of the first 1,000 lookups is 7.5 ms, while the median stays at about 3 µs; once the pages in use are cached, lookups take microseconds. With `Balanced` and `Speed` the first checks after a restart or a refresh can take a few milliseconds more. File reads (`Memory`) have a short tail: a median of 0.48 ms and p99 of 0.78 ms (in the prototype's run), since each lookup reads only its own buckets.

## Logging and tracing

The client's last constructor parameter, `telemetry`, takes an `OpenUrzednikTelemetry` with `Logger`, `TraceSource` and `Metrics`, as the [White List clients](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList/README.md#logging-and-tracing) do. Without them it logs nothing, and on .NET 10 and later it records spans and metrics on the `OpenUrzednik.MF.WhiteList.FlatFile` source and meter (`WhiteListFlatFileTelemetry.SourceName`); on the `netstandard2.0` build (.NET Framework, .NET 8 and .NET 9) it records none. Logs go to a category named after the client's full type name. The disk store's constructor takes an `OpenUrzednikTelemetry` too, for its one log event (`StoredDayDamaged`, below); it records no spans or metrics. The refresher's last constructor parameter, `telemetry`, takes one for its spans and metrics on the same source and meter, and for its two log events (`ArchiveDamaged` and `DamagedDayImported`, below); the download client it's given keeps its own telemetry. No tag, log entry or error carries a hash from the lists: they hold days, sizes, counts and outcomes (a checksum error carries only the file's checksums).

## Telemetry reference

Within a major version, the names below don't change: the source and meter, span names, the metric's name, unit and tags, `error.type` values, logger categories and event ids. Minor versions may add spans, metrics, tags and events. Log message text and properties may change in any version, so filter logs by event id, not by text.

### Spans

Each method starts one span on the `OpenUrzednik.MF.WhiteList.FlatFile` source; a download has each HTTP request as its child `mf_white_list_flat_file.http.get` (more than one when it resumes), and a refresh, restore or repair has the download client's span and its own import or replace span as children. All spans are of kind `Internal`.

| Span | Method | Tags |
|---|---|---|
| `mf_white_list_flat_file.download.download` | `DownloadAsync` | `mf_white_list_flat_file.date`, `mf_white_list_flat_file.archive_length`, `mf_white_list_flat_file.active_count`, `mf_white_list_flat_file.exempt_count` |
| `mf_white_list_flat_file.download.open_archive` | `OpenArchiveAsync` | `mf_white_list_flat_file.date`, `mf_white_list_flat_file.archive_length`, `mf_white_list_flat_file.active_count`, `mf_white_list_flat_file.exempt_count` |
| `mf_white_list_flat_file.download.open_binary` | `OpenBinaryAsync` | `mf_white_list_flat_file.date`, `mf_white_list_flat_file.file_length`, `mf_white_list_flat_file.active_count`, `mf_white_list_flat_file.exempt_count` |
| `mf_white_list_flat_file.check.nip_bank_account` | `CheckNipBankAccountAsync` | `mf_white_list_flat_file.date`, `mf_white_list_flat_file.transformation_count`, `mf_white_list_flat_file.candidate_count`, `mf_white_list_flat_file.list`, `mf_white_list_flat_file.virtual_account` |
| `mf_white_list_flat_file.check.nip` | `CheckNipAsync` | `mf_white_list_flat_file.date`, `mf_white_list_flat_file.transformation_count`, `mf_white_list_flat_file.list`, `mf_white_list_flat_file.virtual_account` |
| `mf_white_list_flat_file.refresh.refresh` | `RefreshAsync` of `WhiteListFlatFileRefresher` | `mf_white_list_flat_file.date`, `mf_white_list_flat_file.source`, `mf_white_list_flat_file.damaged_blocks` |
| `mf_white_list_flat_file.refresh.restore` | `RestoreAsync` of `WhiteListFlatFileRefresher` | `mf_white_list_flat_file.date`, `mf_white_list_flat_file.source`, `mf_white_list_flat_file.damaged_blocks` |
| `mf_white_list_flat_file.refresh.import` | the refresher's import of a fetched day, a child of the refresh or restore span, or of the repair span when the hot store can't replace a day | `mf_white_list_flat_file.date`, `mf_white_list_flat_file.active_count`, `mf_white_list_flat_file.exempt_count` |
| `mf_white_list_flat_file.refresh.repair` | `RepairAsync` of `WhiteListFlatFileRefresher` | `mf_white_list_flat_file.date`, `mf_white_list_flat_file.source`, `mf_white_list_flat_file.swap` |
| `mf_white_list_flat_file.refresh.replace` | the refresher's replace of the stored day, a child of the repair span | `mf_white_list_flat_file.date`, `mf_white_list_flat_file.active_count`, `mf_white_list_flat_file.exempt_count` |
| `mf_white_list_flat_file.http.get` | each request of `DownloadAsync`: the first, and each resume of a broken download | `http.request.method`, `server.address` (e.g. `wykazpodatnikowvat.mf.gov.pl`), `server.port`, `url.path` (e.g. `/plikplaski/20261213.7z`), `http.response.status_code`, `http.request.resend_count` (on a resume: 1 for the first, 2 for the second, …) |

Tag values: `mf_white_list_flat_file.date` is the requested day as `yyyy-MM-dd`; `archive_length` and `file_length` are the bytes downloaded or copied; `active_count` and `exempt_count` are the numbers of hashes in the two lists, set only on success. Of a check: `transformation_count` is the day's number of rounds; `candidate_count` the number of mask candidates, set only after the pair's own hash wasn't found; `list` is `active`, `exempt` or `none`; `virtual_account` whether a mask matched. Of a refresh, a restore or a repair: `source` is where the day came from, as the result's `Source` (`WhiteListFlatFileRefreshSource`) says too: `hot_store` (the hot store had the day), `archive` (the archive store), `download` (the ministry, also when it replaces a damaged archive), `previous_archive` (the day's previous archive, restored instead of a damaged one, `WhiteListFlatFileOptions.DamagedArchive`) or `ministry_archive` (the day's original in the ministry archive store, restored after both archives failed, #628); a failed call keeps the last source it tried (a ministry archive store that fails to open the original counts as tried, one that doesn't have the day doesn't), and the tag isn't set when the hot store returns another error than `NotFoundError`, or when a repair doesn't find the day there; `damaged_blocks` is the result's `DamagedBlockCount`, set only when a refresh or a restore imported a day with damaged blocks ([Damaged archives](#damaged-archives)); the import and the replace set `active_count` and `exempt_count` from the day they store, also when they fail. Of a repair: `swap` is `replace` (one swap in the store) or `delete_import` (a delete, then an import), set once the new day is ready. A failed span has the `Error` status and an `error.type` tag with the error code. A method that throws, a cancelled call included, gets `error.type` `_OTHER`.

### Metrics

Each method records one measurement on the `OpenUrzednik.MF.WhiteList.FlatFile` meter when it ends, while its span is still current.

| Instrument | Kind, unit | Tags |
|---|---|---|
| `openurzednik.client.operation.duration` | histogram, seconds (`s`) | `openurzednik.operation` (the method's span name above), `openurzednik.provider` (`mf_white_list_flat_file`), `error.type` (only on failure), `server.address`, `server.port` (only for a download) |

The duration covers the whole call: the download or copy and the decoding. Most `notFound` failures of `DownloadAsync` are days not published yet or expired; they don't mean the host is down.

### Log events

Every entry has an event id; `WhiteListFlatFileLogEvents` lists them as constants, and the event name is the constant's name. The `{provider}` property is `mf_white_list_flat_file`.

| Id | Name | Level | When |
|---|---|---|---|
| 1001 | `RequestTimedOut` | Warning | A download timed out (`WhiteListFlatFileOptions.Timeout`, `HttpClient.Timeout` or a resilience handler's timeout). |
| 1002 | `ConnectionFailed` | Warning | The host couldn't be reached (DNS, TLS, connection), or the body broke or ended before its `Content-Length` (also when the download resumes after it). |
| 1003 | `RequestRejected` | Warning | A resilience handler rejected the request. |
| 1101 | `NotFound` | Debug | A 404 for a day of the last 30 days. A day not published yet or expired writes `ErrorResponse` instead. |
| 1102 | `BadRequest` | Warning | The host returned 400. |
| 1103 | `Unauthorized` | Warning | The host returned 401 or 403. |
| 1104 | `RequestTimeoutStatus` | Warning | The host returned 408. |
| 1105 | `RateLimited` | Warning | The host returned 429. Not written today: `ErrorResponse` covers every 429. |
| 1106 | `ServiceUnavailable` | Warning | The host returned a 5xx status. |
| 1107 | `UnexpectedStatus` | Warning | The host returned another non-success status. |
| 1108 | `ErrorResponse` | Warning | A 404 of a day not published yet or expired, or a 429, became one of the provider's errors. |
| 1109 | `ErrorBodyUnreadable` | Debug | The body of an error response couldn't be read. |
| 1201 | `EmptyResponse` | Error | Not written today: an archive isn't JSON. |
| 1202 | `DeserializationFailed` | Error | Not written today: an archive isn't JSON. |
| 1203 | `DecodingFailed` | Error | A download was longer than 1 GiB, its compressed body couldn't be decompressed, or a resume got a `206` that isn't the rest of the archive. |
| 2001 | `ValidationFailed` | Debug | `DownloadAsync` of a day after tomorrow (no request was sent), or a check of an invalid NIP or account (the store wasn't asked). |
| 2002 | `FileRejected` | Warning | An archive or binary day file failed a check. Only the operation, the day and the error code are logged. |
| 2003 | `DayNotFound` | Warning | A check asked for a day the hot store doesn't have. Only the operation and the day are logged. |
| 2004 | `StoreFailed` | Warning | The hot store returned an error to a check, or a day's info that doesn't fit it. Only the operation, the day and the error code are logged. |
| 2005 | `StoredDayDamaged` | Warning | The disk store's check of a stored day file failed, or a lookup found a prefix index that doesn't fit its list (once per opened file). Only the day, the error code and the `DamagedDay` handling are logged; for a damaged 4 KiB block, the day, the block's offset and the handling, once per block. |
| 2006 | `ArchiveDamaged` | Warning | The refresher found a day's archive in the archive store damaged and replaced it with a checked download, restored the day's previous archive (`WhiteListFlatFileOptions.DamagedArchive`) or restored the day from its original in the ministry archive store (#628). Only the day, the damaged archive's error code and where the day came from (`download`, `previous_archive`, `ministry_archive`) are logged. |
| 2007 | `RefreshSucceeded` | Information | The hosting package's daily refresh brought a day into the hot store or found it there. Only the day, the attempt, where the day came from (`hot_store`, `archive`, `download`, `previous_archive`, `ministry_archive`), the day's numbers of active and exempt entries and the number of days the limits deleted are logged. |
| 2008 | `RefreshAttemptFailed` | Warning | An attempt of the daily refresh returned an error; it tries again. Only the day, the attempt, the error code and the time of the next attempt (UTC) are logged. |
| 2009 | `RefreshFileSystemFailed` | Warning | An attempt of the daily refresh failed on the local file system (`IOException`, `UnauthorizedAccessException`); it tries again. The exception, the day, the attempt and the time of the next attempt are logged. |
| 2010 | `RefreshGaveUp` | Error | The daily refresh used up a day's attempts (`MaxRefreshAttempts`); it tries again at the next day's refresh time. Only the day, the number of attempts and the time of the next attempt are logged. |
| 2011 | `DamagedDayImported` | Warning | The refresher imported a day more than 30 days back with damaged blocks from its archive or previous archive, so the lookups that read them fail ([Damaged archives](#damaged-archives)). Only the day, where the day came from (`archive`, `previous_archive`) and the number of damaged blocks are logged. |
| 2012 | `RepairSucceeded` | Information | The hosting package repaired a day the disk store reported as damaged ([A damaged hot day](#a-damaged-hot-day)). Only the day, the attempt, where the day came from (`archive`, `download`, `previous_archive`, `ministry_archive`) and its numbers of active and exempt entries are logged. |
| 2013 | `RepairAttemptFailed` | Warning | An attempt of a repair returned an error. Only the day, the attempt, the error code and the time of the next attempt (UTC; `none` after the last one) are logged. |
| 2014 | `RepairFileSystemFailed` | Warning | An attempt of a repair failed on the local file system (`IOException`, `UnauthorizedAccessException`). The exception, the day, the attempt and the time of the next attempt (`none` after the last one) are logged. |
| 2015 | `RepairGaveUp` | Error | The repair of a day used up its attempts (`MaxRefreshAttempts`); the day stays damaged until the store reports it again, or is missing when the last attempt lost it. Only the day and the number of attempts are logged. |
| 2016 | `RepairDayMissing` | Warning | A repair found the day missing from the hot store on its second or a later attempt and ended: a failed attempt lost it ([A damaged hot day](#a-damaged-hot-day)), or something else deleted it. `RefreshAsync` or `RestoreAsync` brings it back. Only the day and the attempt are logged. |

## .NET Framework

SharpCompress's assembly version changes with every release. An app on .NET Framework that resolves a newer SharpCompress than the one this package was built against needs a binding redirect. Automatic binding redirects are on by default for desktop apps on .NET Framework 4.5.1 and later (`<AutoGenerateBindingRedirects>true</AutoGenerateBindingRedirects>` in the project file; web apps need the redirect added to `web.config`). A test or library project that runs on .NET Framework also needs `<GenerateBindingRedirectsOutputType>true</GenerateBindingRedirectsOutputType>`. See [Redirect assembly versions](https://learn.microsoft.com/dotnet/framework/configure-apps/redirect-assembly-versions) on Microsoft Learn.

## Sources

[What a check proves](#what-a-check-proves) and the publication and download notes rely on these sources and on the project's reading of them, recorded in [ADR-0027](https://github.com/milten89/OpenUrzednik.NET/blob/main/docs/adr/0027-white-list-flat-file-storage-and-lookup.md) (**Evidence**). The acts and their later amendments were checked on 29.12.2026 through the Sejm's ELI API (`api.sejm.gov.pl`), and the ministry's pages on the same day. The library gives no legal advice.

- The ministry's [flat-file page](https://www.gov.pl/web/kas/plik-plaski) and its [technical specification of 30.09.2026](https://www.gov.pl/attachment/768ee5d0-c177-4184-90dc-83b4a27353c6): publication after 00:01 (point 2), the download limit (point 7), what the file confirms (point 8), the statuses it holds (point 12) and the last 30 days (point 14).
- The ministry's [questions and answers on the VAT taxpayers list](https://www.gov.pl/web/kas/pytania-i-odpowiedzi): how a flat-file check is shown, and keeping a negative check.
- The ministry's [explanations of 20.12.2019 on the VAT taxpayers list](https://www.gov.pl/web/finanse/objasnienia-podatkowe-z-dnia-20-grudnia-2019-r-wykaz-podatnikow-vat) (objaśnienia podatkowe): the payer checks the account and bears the liability of art. 117ba. They don't mention the flat file.
- The Tax Ordinance, [Dz.U. 2026 poz. 622](https://api.sejm.gov.pl/eli/acts/DU/2026/622/text.pdf): art. 117ba (joint liability for a payment to an account that isn't on the list on the day the transfer is ordered) and art. 118 § 1 (5 years from the end of the year the arrears arose, for a decision on a third party's liability). Its later amendments change neither rule: [Dz.U. 2026 poz. 846](https://api.sejm.gov.pl/eli/acts/DU/2026/846/text.pdf), in force since 01.10.2026, only adds art. 117ba § 3a, on who may sign the notification of a payment to an account that isn't on the list.
- The VAT act, [Dz.U. 2026 poz. 1263](https://api.sejm.gov.pl/eli/acts/DU/2026/1263/text.pdf): art. 96b (the list and the days it answers for). Its two later amendments, Dz.U. 2026 poz. 1446 and 1556, don't change art. 96b.
- The Entrepreneurs' Law (Prawo przedsiębiorców), [Dz.U. 2025 poz. 1480](https://api.sejm.gov.pl/eli/acts/DU/2025/1480/text.pdf): art. 19 (transactions over 15,000 PLN), which art. 117ba § 3 refers to.
- [Dz.U. 2026 poz. 1371](https://api.sejm.gov.pl/eli/acts/DU/2026/1371/text.pdf): its art. 1 pkt 2 and art. 2 pkt 4 rewrite art. 22p ust. 1 PIT and art. 15d ust. 1 CIT from 01.01.2027 (art. 6), so the cost rule no longer depends on the list; its art. 3 ust. 2 keeps the earlier wording of both for payments of invoices issued before 2027.

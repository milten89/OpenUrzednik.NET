---
status: accepted
date: 2026-12-11
confidence: medium
decision-makers: milten89
---

# 0027. MF White List flat file: packages, caches, store contracts and lookup

## Context and Problem Statement

The Ministry of Finance publishes the VAT White List every day as a flat file: a 7z archive with one JSON file of hashes ([page](https://www.gov.pl/web/kas/plik-plaski), [specification of 30.09.2026](https://www.gov.pl/attachment/768ee5d0-c177-4184-90dc-83b4a27353c6)). [ADR-0024](0024-dependency-policy-with-a-7z-reader.md) approved SharpCompress to read it in the planned package `OpenUrzednik.MF.WhiteList.FlatFile` and left storage and lookup to a record of their own. How does the library get each day's file reliably, keep the data for checks and the archives for later, look a NIP and an account number up, and let apps keep both somewhere else (a database, a cache, object storage) without the library knowing every store?

What the specification says (points of 30.09.2026):

* The file is published "codziennie po godzinie 00:01" (point 2; the ministry's page says about 07:00 at first, 00:01 later). Downloading "może być limitowane"; a block is lifted "około godziny 24:00 danego dnia" (point 7). Archives of the last 30 days can be downloaded (point 14).
* The file confirms "wystąpienie danej pary: numeru NIP oraz numeru rachunku … na Wykazie podatników VAT, aktualnych na dzień generowania pliku" (point 8). Neither the specification nor the page says what a taxpayer should keep as proof of a flat-file check; the ministry's [FAQ](https://www.gov.pl/web/kas/pytania-i-odpowiedzi) does (**Evidence**, below), and for the API the proof is its `requestId` ([ADR-0023](0023-mf-white-list-provider.md)).
* There is no test server: the page publishes 17 test pairs (NIP, account) and a test JSON that goes with them (`20191121.json`; a copy with another header date, `20260930.json`), no test archive.

Measured on the archive of 20.11.2026 (`20261120.7z`):

* The archive is 248,926,546 bytes; the JSON inside, 501,913,574 bytes. It holds `naglowek` (the date, `liczbaTransformacji` = `"5000"` and the schema), `skrotyPodatnikowCzynnych` (3,341,992 hashes), `skrotyPodatnikowZwolnionych` (348,169 hashes) and `maski` (1,508 masks of virtual accounts, 944 banks, at most 23 per bank). Each list is sorted, without duplicates; each hash is 128 lowercase hex characters, 64 bytes, so the two lists are 236 MB in binary.
* A hash is `date (YYYYMMDD) + NIP (10 digits) + account (26 digits)`, or without the account for a NIP-only entry, put through `liczbaTransformacji` rounds of `s = lowercase_hex(SHA-512(UTF-8(s)))`. Verified against the 17 test pairs (whose header date is wrong: they match `20191121`).
* One chain of 5,000 rounds costs 3.5 ms on .NET 10 (`SHA512.HashData` over spans; 11 ms with a naive implementation) and 18 ms on .NET Framework 4.8 (naive). The date is part of every hash, so every day's data is new: a day is imported whole, never updated.

## Decision Drivers

* One line for the default case with DI (ADR-0026), and a few lines without it; no store to install for the default.
* No identifiers in stores, logs, spans or errors (ADR-0023, ADR-0025): a hash of `date + NIP + account` can be recomputed, so it is pseudonymous personal data too.
* Other places for the data (a database, Redis, …) and for the archives (S3, Azure Blob, …) as separate packages with their own dependencies, without a change to the base flat-file package.
* Public contracts that are frozen once released (ADR-0029) and can still grow.
* A reliable daily refresh: the download may be limited or fail, the file may not be published yet.
* No new dependency beyond ADR-0024 in the base flat-file package unless a measurement shows the gain; netstandard2.0 support (ADR-0005); bounded memory (the 500 MB JSON is never loaded whole).
* Apps differ in what they can spare: a server with many checks at once, an app that waits on one check, a container with a small memory limit.

## Considered Options

* Package split: a base package with the built-in disk stores, plus one package per store with a dependency; or every store, the disk ones included, in a package of its own
* Store contracts: public interfaces that grow through new interfaces checked with `is`; or public abstract base classes
* What a store receives: a raw `Stream` of a binary format; or decoded, sorted hashes through independent readers
* The hash: `ReadOnlyMemory<byte>` of 64 bytes; or a 64-byte struct
* Store failures: thrown exceptions; `OpenUrzednikResult`; or `OpenUrzednikResult` with a Core condition type for failures of the local file system
* Retention: each store's own option; central limits of days, files and bytes that the refresher enforces through the contracts; or central limits of days and files, with a size limit in the options of each store that can have one
* Which hot days a refresh or a restore drops: a fixed rule in the refresher; or a pluggable retention policy with that rule as its default
* Store configuration: typed options per store; the stores as properties of the flat-file options; or a universal provider name with a connection string
* Mask lookup: all candidates in one store call; or the exact hash first and the masks only after a miss
* Evidence: the matched hash in the result; or the file's date in the result, with a faithful copy of the day's file in the cold cache
* The cold-cache format: always the ministry's `.7z`; a transform inside each archive store; a one-way hook before saving; or a two-way archive format (encode before saving, decode on restore), with the ministry's `.7z` or the library's binary day file by default
* The scheduled refresh: in the DI package; or the refresh logic in the base package and a thin hosting package
* The built-in hot store: an in-memory array; a sorted binary file with a prefix index, read through file reads, loaded into managed memory on request, or memory-mapped; a folder per hash prefix; SQLite in the base package
* Performance: one implementation for every app; separate options for each place where speed costs memory or threads; or three profiles (Memory, Balanced, Speed) as presets of those options
* The binary day file's checksum: SHA-256 (in the BCL); SHA-512 (in the BCL); or XXH128 (`System.IO.Hashing`)

## Decision Outcome

Chosen options: the base package with the built-in disk stores, store packages only for stores with dependencies; interfaces that grow through new interfaces; decoded, sorted hashes through independent readers; a 64-byte struct; results, not exceptions, except the documented `IOException` and `UnauthorizedAccessException` of the app's own file system; central limits of days and files, with size limits in the stores' options, and the hot days to drop chosen by a pluggable retention policy; typed options per store; the exact hash first; the file's date in the result, no hash, and a faithful copy of each checked day as the basis of evidence; a two-way archive format, the library's binary day file by default, with an option to keep the ministry's `.7z` as well; the refresh logic in the base package with a thin hosting package; one memory-mapped file per day with a prefix index as the default hot store, and an in-memory store as a built-in option (both confirmed by #362's measurements, below); three performance profiles, Balanced by default, as presets of the few options where speed costs memory or threads, with `System.IO.Hashing` for the binary day file's checksum (#464's measurements, below). Together they keep the default to one package and one line with DI, keep identifiers and file formats away from stores, and leave each store package free to bring its own dependency.

**Packages** (`OpenUrzednik.MF.WhiteList.FlatFile` is a variant by [ADR-0016](0016-next-providers-and-package-naming.md); the DI and hosting packages each depend on the one above them, and a store package depends on the base flat-file package only). The hosting package is an integration package of [ADR-0024](0024-dependency-policy-with-a-7z-reader.md), named after the integration it plugs into (`Microsoft.Extensions.Hosting`), as `.DependencyInjection` is, and limited to `Microsoft.Extensions.Hosting.Abstractions`; a store package (`<Package>.<Store>`) is a provider variant with an approved third-party dependency, approved in the store's own ADR as ADR-0024 requires:

| Package | Contents | Third-party dependencies |
|---|---|---|
| `OpenUrzednik.MF.WhiteList.FlatFile` | Download, checksum, unpack, decode, the hash chain and masks, the checks, the refresher, both store contracts, the archive-format contract and the retention-policy contract, the default retention policy, the disk and in-memory hot stores, the disk archive store and both built-in archive formats | SharpCompress (ADR-0024); `System.IO.Hashing` for the binary day file's checksum (**Performance profiles**, below) and the 7z start header's CRC-32 |
| `OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection` | Registration, options set through `Action<TOptions>`, replacing either store, the archive format or the retention policy, the rejection handler of the download client ([#360](https://github.com/milten89/OpenUrzednik.NET/issues/360)) | `Microsoft.Extensions.Http`, `.Options` and `Polly.Core`, as ADR-0024 allows DI packages |
| `OpenUrzednik.MF.WhiteList.FlatFile.Hosting` | A hosted service that runs the refresher every day ([#361](https://github.com/milten89/OpenUrzednik.NET/issues/361)) | `Microsoft.Extensions.Hosting.Abstractions`, an abstraction at its lowest version, 8.0.0 (approved by the maintainer on 2026-11-22) |
| `OpenUrzednik.MF.WhiteList.FlatFile.Redis`, `.S3`, … | One hot or archive store each, when an app needs it; no DI code (the DI package registers any store, below) | Each one's own, approved in its own ADR |

No SQLite store package is planned: #362 measured a SQLite store well behind the built-in disk store (the numbers are with the discarded hot-store options, below). The hot store contract still lets an app write one.

**Names:** the type prefix is `WhiteListFlatFile` (`WhiteListFlatFileTelemetry`, `WhiteListFlatFileLogEvents`, every public type below); the short name is `mf_white_list_flat_file` (ADR-0016), used in span names, tags, the `{provider}` log property and the `openurzednik.provider` metric tag.

**The base package's public API is enough.** A flat-file check returns the VAT status of the list that matched as the base package's `VatStatus` (root namespace, [ADR-0026](0026-client-api-with-one-public-namespace-per-provider.md)); everything else is new and lives in the flat-file packages. Nothing in `OpenUrzednik.MF.WhiteList` changes for the flat file: its released 1.1 API is enough.

**The checks** (`IWhiteListFlatFileVerifier`, a caller-only interface (`[CallerOnlyInterface]`, ADR-0029) that may gain methods in a minor version; `WhiteListFlatFileVerifier` has the constructors `(IWhiteListFlatFileStore store)` and `(IWhiteListFlatFileStore store, WhiteListFlatFileOptions? options = null, TimeProvider? timeProvider = null, OpenUrzednikTelemetry? telemetry = null)`):

* `CheckNipBankAccountAsync(string nip, string bankAccount, DateTime date, …)` and `CheckNipAsync(string nip, DateTime date, …)` return `OpenUrzednikResult<WhiteListFlatFileCheckResult>`, a sealed record of `VatStatus? VatStatus` (`Active` or `Exempt` for the list that matched; `null` when the pair isn't in the file; never `NotRegistered`, which the file doesn't hold), `bool VirtualAccount` (matched through a mask) and `DateTime FileDate` (the day of the file that answered).
* The NIP goes through the shared validator (masked errors, ADR-0023); the account is checked only for its format, 26 digits after the shared normalization (spaces, hyphens and the `PL` prefix removed), without the NRB check digits: the ministry's own test accounts fail them but are on the list, so a mistyped account isn't a `ValidationError`, it just isn't found. The verifier reads the day's info (masks, number of rounds) from the store, looks the exact hash up first (one chain), and only after a miss, when the account's bank has masks, builds the mask candidates as the specification describes and looks them up in a second call. The lowest matching candidate wins.
* A day the store doesn't have is the sealed `WhiteListFlatFileDayNotFoundError : NotFoundError`; the verifier knows only the hot store, so restoring the day is the refresher's job (`RestoreAsync`). Download failures are the provider's error types (ADR-0031). Data that arrives but fails a check is a new Core condition type, `IntegrityCheckFailedError` (`ErrorCode = "integrityCheckFailed"`, `IntegrityCheckFailedException`; an additive change, ADR-0031; not sealed, so providers can add details), for any provider that downloads data with a checksum, a signature or a known size. The base type carries no details. Core's unsealed `ChecksumMismatchError : IntegrityCheckFailedError` (same `Code` and exception, as a condition's typed details keep its code) carries the checksum's `Algorithm` (`"SHA-512"`, `"XXH128"`) and both checksums, `Expected` and `Actual` (hex, never personal data; metadata `algorithm`, `expected`, `actual`). The flat file returns sealed subclasses, one per failure: `WhiteListFlatFileChecksumMismatchError : ChecksumMismatchError` (the JSON against its `.sha512sum`, or the binary day file against its XXH128 checksum); the others derive from `IntegrityCheckFailedError`, and all but the missing and the invalid checksum carry typed details of their own, with metadata keys of their own (ADR-0031): `WhiteListFlatFileChecksumMissingError` (no `.sha512sum` entry; no details), `WhiteListFlatFileChecksumInvalidError` (a `.sha512sum` entry that is empty, longer than 1 KiB or holds no checksum; no details), `WhiteListFlatFileDateMismatchError` (the file's date isn't the requested day; `DateTime ExpectedDate` and `ActualDate`, ISO dates in the metadata), `WhiteListFlatFileHeaderInvalidError` (the binary day file's header, or a prefix index or the masks it describes, doesn't fit; `string Field` names the field or section), `WhiteListFlatFileCountMismatchError` (the binary day file's length against its counts; `long ActiveCount` and `ExemptCount`, `int MaskCount`, `long ExpectedLength` and `ActualLength`) and `WhiteListFlatFileNotSortedError` (the sort order of either list, in the binary day file or the JSON; the list, `WhiteListFlatFileList List` (`Active` or `Exempt`, the enum of `WhiteListFlatFileMatch` below, by name in the metadata), and the position of the first hash out of order, `long Index`, never the hash). JSON that can't be parsed stays a `SerializationError`.

**Getting a day** (`WhiteListFlatFileDownloadClient`, the two constructors of ADR-0026 with an `HttpClient`):

* `DownloadAsync(DateTime date, …)` downloads the archive through a new streaming method of the shared HTTP layer (ADR-0019), to the work directory. The options' timeout covers the whole download (default 30 minutes); the HTTP request uses the same display-path and telemetry rules as the API clients. A 404 is read by the requested day and today in Warsaw: for today or tomorrow it is "not published yet", for a day more than 30 days back "deleted", and `WhiteListFlatFileNotPublishedError` and `WhiteListFlatFileExpiredError`, sealed provider subclasses of `HttpNotFoundError` with the requested `DateTime Date`, tell the two apart (ADR-0031); a 404 for a day in between, which the ministry should still have, stays the plain `HttpNotFoundError`. The download limit (point 7) is `WhiteListFlatFileRateLimitExceededError`, a sealed provider subclass of `HttpRateLimitExceededError` whose `RetryAfter` is the server's `Retry-After` when present and otherwise the time until midnight in Warsaw, as ADR-0023 decides for the API; its `RetryAfterEstimated` is `true` in the second case. The DI package sets the download client's `HttpClient.Timeout` to the options' timeout; an app that adds a resilience handler to that client must raise the handler's total and attempt timeouts above it (the standard handler's defaults would cancel the download), and the README shows how. The host supports HTTP `Range` (checked for #450 on 14.12.2026: `Accept-Ranges: bytes`, a 206 for `bytes=0-31`, `Last-Modified` but no `ETag`); resuming a broken download with it is a later step, [#457](https://github.com/milten89/OpenUrzednik.NET/issues/457).
* `OpenArchiveAsync(DateTime date, Stream archive, …)` opens an archive from anywhere (the archive store, a file); it is copied to the work directory first, because a 7z archive needs random access.
* `OpenBinaryAsync(DateTime date, Stream file, …)` opens a day kept in the library's binary day file (the binary archive format, below), copied to the work directory first; it checks the header, the XXH128 checksum of the content, the counts against the length, the sort order, both prefix indexes and the masks.
* `date` is the day the caller expects, as for `DownloadAsync`: a file of another day is a `WhiteListFlatFileDateMismatchError`.
* Failures of the local file system are the app's environment, not the transport's or the data's: an `IOException` or `UnauthorizedAccessException` from the work directory (a full disk, missing permissions) propagates from all three methods, documented on each, as from `WhiteListFlatFileHashReader.ReadAsync` (below), and so does one from the destination stream of the shared HTTP layer's streaming method. The package-wide rule is under **Local file-system failures** (below).
* `DownloadAsync` and `OpenArchiveAsync` check the JSON against the archive's `.sha512sum` entry, read it with `Utf8JsonReader` as a stream, check that each list is strictly ascending (sorted, no duplicates; one comparison per hash, a `WhiteListFlatFileNotSortedError` otherwise, because a store's binary search would give false misses on an unsorted list), and decode it once into a working file in the **binary day file** format: a header (a magic number, a version, the date, the number of rounds, the counts, the offsets of the sections and an XXH128 checksum of the content), the two sorted lists, 64 bytes per hash, one 64K-entry prefix index per list (256 KB each) and the masks. Before they return the day, they check the written file as `OpenBinaryAsync` checks one (#497), so a file damaged between the write and the store is rejected with the check's error and deleted, and both stores only ever get checked files. All three return a `WhiteListFlatFileDay` over that file, which also carries the day's masks and number of rounds.

**Local file-system failures** (the whole base package): a failure of the app's own file system, an `IOException` or `UnauthorizedAccessException` (a full disk, missing permissions, a file another process locks against a write or rename the library needs), is the machine's problem, which no caller fixes in code. It stays a documented exception (`<exception>` on each method) in every type of the base package that touches the work directory or a built-in store's files: the download client, the hash readers, the built-in hot stores, the built-in archive store and archive formats, and the refresher; the verifier passes a built-in store's exception through. No Core condition type describes it. Library code catches the two types only to clean up (or to resume a hash reader from `Position`) and then rethrows: a partial file is deleted, and a failed import leaves the stored days as they were (a re-import keeps the old copy). A delete that the operating system defers (a day another process still maps, a working file it won't delete yet) isn't a failure and throws nothing. Only the hosting package handles the two types: it catches them by type, logs them and tries again on its next run. A store package that keeps its data elsewhere (a database server, a bucket, a cache service) maps its own library's exceptions to results, as its ADR decides.

**The refresher** (`WhiteListFlatFileRefresher`, base package; it takes the download client, both stores, an optional archive format (default: the library's binary day file), an optional second archive store for the ministry's originals (below), the options, a `TimeProvider` and telemetry):

* `RefreshAsync(…)` (today in Warsaw) and `RefreshAsync(DateTime date, …)`, two overloads as ADR-0023 decides for an optional date, run one attempt and return a result: nothing to import when the hot store has the day (the retention policy still runs, with no added day); restore from the archive store when it has the archive; otherwise download, encode the archive with the archive format and save it to the archive store (with a ministry archive store, also the ministry's `.7z` as downloaded, to that store, below), import into the hot store, dispose the day. With `ColdCacheMaxFiles = 0` it skips the encoding and the save, and no archive store is needed. Then it applies the hot-cache retention policy (below) and the cold cache's limit, and `MinistryArchiveMaxFiles` in a ministry archive store (oldest file first, never the day it just saved). A failure, a returned error or a local file-system exception (above), keeps everything it had.
* The dated methods of the verifier, the download client and the refresher get `DateOnly` overloads in `WhiteListFlatFileDateOnlyExtensions` on .NET (ADR-0005); the store, archive-format and retention-policy contracts stay on `DateTime`.
* `RestoreAsync(DateTime date, …)` imports a day from the archive store into the hot store, through the archive format's decode, and then applies the retention policy too. A check never does this by itself: a restore (about 0.5 s from the binary day file, about 22 s from the `.7z`, on .NET 10, #362) doesn't belong in a check. To check a past day (an audit of a day 4 days back), the app restores it and then calls the verifier with that date.
* Retries over time (the file not published yet, a failed download, a limit lifted at midnight, a local file-system failure) belong to whoever schedules it: the hosting package, a cron job or a timer.

**The caches** (`WhiteListFlatFileOptions`, validated on start):

```csharp
public sealed class WhiteListFlatFileOptions
{
    public static readonly string DefaultDownloadUrl;   // the ministry's address from the specification
    public string? DownloadUrl { get; set; }       // null: DefaultDownloadUrl
    public string? WorkDirectory { get; set; }     // default: a fixed folder under local application data, next to the disk stores' default directories
    public TimeSpan? Timeout { get; set; }         // the whole download; null: 30 minutes (not HttpClient.Timeout, unlike the API options)
    public int HotCacheMaxDays { get; set; } = 2;  // imported days; at least 1
    public int ColdCacheMaxFiles { get; set; } = 30;   // archives; 0 switches the cold cache off
    public int MinistryArchiveMaxFiles { get; set; } = 30;   // ministry's .7z files, only with a ministry archive store; at least 1
    public void Validate();                        // called by the DI package's ValidateOnStart (ADR-0024)
}
```

* The refresher enforces the limits through the stores' `ListDaysAsync`/`DeleteDayAsync` and `ListAsync`/`DeleteAsync`, so every store obeys the same rules: `ColdCacheMaxFiles` directly, `HotCacheMaxDays` as the input of the default retention policy (a custom policy decides on its own).
* Which hot days go is decided by a retention policy, so one hot store serves daily checks and audits:

  ```csharp
  public interface IWhiteListFlatFileRetentionPolicy
  {
      IReadOnlyList<DateTime> SelectDaysToDelete(WhiteListFlatFileRetentionContext context);
  }

  public sealed class WhiteListFlatFileRetentionContext       // created only by the refresher; may gain members
  {
      public IReadOnlyList<DateTime> StoredDays { get; }       // what the hot store lists, after the import
      public DateTime? AddedDay { get; }                       // null when a refresh had nothing to import
      public WhiteListFlatFileRetentionReason Reason { get; }  // Refresh, Restore
  }
  ```

  The context holds only what the refresher alone knows at the call. A policy that needs a clock or settings takes them in its constructor (a `TimeProvider`, its own typed options), as a store does. The refresher calls the policy after each `RefreshAsync` and `RestoreAsync` and deletes, once each, only the returned days that are in `StoredDays` and aren't `AddedDay`; anything else in the result is ignored, and a `null` result is an `InvalidOperationException`. A policy is a synchronous function without I/O; one that throws is an app bug, and the exception propagates (ADR-0031 allows no `catch (Exception)`). A delete that fails after a successful import doesn't undo the import: the refresh returns that store error, or lets a built-in store's local file-system exception propagate (above), and the next refresh tries again.

  The default, the sealed `WhiteListFlatFileNewestDaysRetentionPolicy(int maxDays)`, compares days by date only. It trims only when the added day is newer than every other stored day, and then keeps the `maxDays` newest; a restored older day, or a refresh with nothing to import, deletes nothing, so today and yesterday stay, and restored days go when the next new day arrives. When no policy is given, the refresher creates it from `HotCacheMaxDays`, so a plain setup sets the limit in one place. With the defaults: hot `[11.12, 10.12]`; `RestoreAsync(07.12)` gives `[11.12, 10.12, 07.12]`; `RestoreAsync(06.12)` gives `[11.12, 10.12, 07.12, 06.12]`; `RefreshAsync` of 12.12 gives `[12.12, 11.12]`. So the default isn't capped during an audit: every restored day stays, about 250 MB each (on the managed heap of every process with the in-memory store), until the next new day arrives (the maintainer's choice of 11.12.2026). An app with other needs (cap restored days, keep restored days for a week, keep month ends) supplies its own policy. A refresh in another process sharing a disk store, or one running during an audit, may drop a restored day before the audit's checks finish: the verifier then returns `WhiteListFlatFileDayNotFoundError`, and the app restores the day again.
* A size limit depends on the store (a disk quota, a bucket's cost, a database's own limits), so it is an option of the store that can have one, which the store enforces after each save, oldest first, never the day it just saved: the disk archive store has `MaxTotalBytes` (default none; below 1 GB, about four archives of today's size, it is a configuration error on start). Where a store keeps its data is its own typed option too.
* The disk stores' directories default to a folder under the user's local application data (`Environment.SpecialFolder.LocalApplicationData`), never the temp folder, where tmpfs, systemd-tmpfiles or Storage Sense may remove kept archives. A machine that has no such folder (an empty path even with `SpecialFolderOption.DoNotVerify`) gets an `InvalidOperationException` from the constructor naming the option to set, never a directory relative to the working directory. The disk store takes a working file over by a rename only when both are on one volume; otherwise it copies it, and the day becomes visible only after the copy.
* Sizes are planned at about 250 MB per day: 236 MB measured on 20.11.2026, with a margin for the list to grow. The defaults keep today and yesterday hot (about 250 MB per day in the disk store) and the last 30 archives cold (about 7.5 GB; about 15 GB with the ministry's originals kept too, below), as many as the ministry keeps.

**The hot store contract:**

```csharp
public interface IWhiteListFlatFileStore
{
    Task<OpenUrzednikResult> ImportAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken = default);
    Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> GetDayAsync(DateTime day, CancellationToken cancellationToken = default);
    Task<OpenUrzednikResult<WhiteListFlatFileMatch>> FindAsync(DateTime day, IReadOnlyList<WhiteListFlatFileHash> hashes, CancellationToken cancellationToken = default);
    Task<OpenUrzednikResult<IReadOnlyList<DateTime>>> ListDaysAsync(CancellationToken cancellationToken = default);
    Task<OpenUrzednikResult> DeleteDayAsync(DateTime day, CancellationToken cancellationToken = default);
}

public sealed class WhiteListFlatFileDay : IDisposable          // created only by WhiteListFlatFileDownloadClient
{
    public DateTime Date { get; }
    public int TransformationCount { get; }
    public IReadOnlyList<string> Masks { get; }                 // not personal data
    public long ActiveCount { get; }
    public long ExemptCount { get; }
    public WhiteListFlatFileHashReader OpenActive(long startIndex = 0);
    public WhiteListFlatFileHashReader OpenExempt(long startIndex = 0);
}

public sealed class WhiteListFlatFileHashReader : IDisposable
{
    public long Position { get; }
    public ValueTask<int> ReadAsync(Memory<WhiteListFlatFileHash> buffer, CancellationToken cancellationToken = default);
}

public readonly struct WhiteListFlatFileHash : IEquatable<WhiteListFlatFileHash>, IComparable<WhiteListFlatFileHash>
{
    public const int Size = 64;   // eight private ulong fields; FromBytes, CopyTo, Equals, CompareTo; ToString without the hash
}

public readonly struct WhiteListFlatFileMatch : IEquatable<WhiteListFlatFileMatch>
{
    public static WhiteListFlatFileMatch None { get; }
    public static WhiteListFlatFileMatch Active(int candidateIndex);
    public static WhiteListFlatFileMatch Exempt(int candidateIndex);
    public WhiteListFlatFileList List { get; }                  // None, Active, Exempt
    public int CandidateIndex { get; }
}
```

* `WhiteListFlatFileDayInfo` is a sealed record of the day's date, number of rounds, masks and counts (with a custom `Equals` for its list, as the conventions require). A store keeps it with the day, so a check in another process reads it from the store.
* A store sees only `WhiteListFlatFileHash` values and the day's info: never a NIP, an account, the JSON or hex. The hashing and the checks stay in the base package, so a store can't get them wrong or hold identifiers.
* `ImportAsync` gets a verified, decoded day; importing a day the store already has keeps the stored day and returns success (the ministry publishes one file per day, so it is the same day again; an app deletes a day first to store it anew). Each `Open…` call returns an independent reader over the working file: a store may read a list again, read both in parallel, resume at a position after a failure, and choose its own batch size (the buffer is its own). The hashes come in the file's sorted order. Disposing the day deletes the working file, unless the built-in disk store took it over through an internal path of the base package; other stores copy what they need through the readers. `Dispose` never throws: a file the operating system won't delete yet (another process holds it) stays in the work directory for a later clean-up.
* `FindAsync` gets all candidates of one lookup in one call; it returns the lowest matching candidate and its list. A day the store doesn't have is a `NotFoundError` from `GetDayAsync`, `FindAsync` and `DeleteDayAsync`: two processes sharing a disk store can both delete a day, and the second gets the `NotFoundError` and treats the day as deleted. `FindAsync` with an empty list of hashes throws `ArgumentException` synchronously, as with `null` (`ArgumentNullException`): a lookup without candidates is a programming error, not a value that fails a check.
* Every method returns its failures as results (ADR-0031): a network store maps its own exceptions to the library's error types (a connection failure to `ConnectionFailedError`, a timeout to `RequestTimeoutError`, …); only caller cancellation, `null` arguments and `FindAsync`'s empty list throw (an argument that fails a format or range check is a returned `ValidationError`), and a built-in store lets an `IOException` or `UnauthorizedAccessException` of the app's own file system propagate, documented on each method (**Local file-system failures**, above).
* `WhiteListFlatFileHashReader.ReadAsync` is an exception to `OpenUrzednikResult` (ADR-0031), as a stream over the library's own working file: it returns the number of hashes read (0 at the end) as a `ValueTask<int>`, because it runs once per batch of an import, and an I/O failure throws `IOException` (or `UnauthorizedAccessException`), which a store may catch by type to resume from `Position`; otherwise it propagates, as a local file-system failure (above).
* `WhiteListFlatFileHash` is exactly 64 bytes, blittable on every target, its bytes kept as eight big-endian `ulong` fields: equality is eight integer comparisons and `CompareTo` compares the fields in order, which compares the bytes in order (big-endian), the order of the ministry's lists, on every target and platform. The reader decodes each hash from its read-ahead buffer of the working file (one copy; an async read can't fill a `Memory<WhiteListFlatFileHash>` as bytes without unsafe code). `ToString()` never returns the hash, so it can't reach a log by accident.

**The archive store contract** (the cold cache):

```csharp
public interface IWhiteListFlatFileArchiveStore
{
    Task<OpenUrzednikResult> SaveAsync(DateTime day, Stream archive, CancellationToken cancellationToken = default);
    Task<OpenUrzednikResult<Stream>> OpenAsync(DateTime day, CancellationToken cancellationToken = default);
    Task<OpenUrzednikResult<IReadOnlyList<WhiteListFlatFileArchiveInfo>>> ListAsync(CancellationToken cancellationToken = default);   // day and size in bytes
    Task<OpenUrzednikResult> DeleteAsync(DateTime day, CancellationToken cancellationToken = default);
}
```

* An archive store keeps the bytes the archive format gives it, unchanged; it never needs to support seeking (the download client copies what `OpenAsync` returns). A missing day is a `NotFoundError`; failures are results, as for the hot store.

**The archive format** (what the cold cache keeps; independent of where an archive store keeps it):

```csharp
public interface IWhiteListFlatFileArchiveFormat
{
    // Before SaveAsync: the ministry's verified archive and the decoded day; returns the bytes to keep.
    Task<OpenUrzednikResult<Stream>> EncodeAsync(WhiteListFlatFileDay day, Stream ministryArchive, CancellationToken cancellationToken = default);
    // On restore: what OpenAsync returned, turned back into a content the download client can open.
    Task<OpenUrzednikResult<WhiteListFlatFileArchiveContent>> DecodeAsync(DateTime day, Stream stored, CancellationToken cancellationToken = default);
}

public sealed class WhiteListFlatFileArchiveContent : IDisposable
{
    public static WhiteListFlatFileArchiveContent MinistryArchive(Stream archive);   // the ministry's .7z
    public static WhiteListFlatFileArchiveContent Binary(Stream file);               // the library's binary day file
    public WhiteListFlatFileArchiveKind Kind { get; }
    public Stream Stream { get; }
}
```

* The default, `WhiteListFlatFileBinaryArchiveFormat`, keeps the binary day file, the format the download client decodes into and the disk store keeps, with its XXH128 checksum in the header. A restore skips unpacking and decoding the JSON: 548.3 ms against 22,430.7 ms from the `.7z` on .NET 10, 839.5 ms against 35,217.6 ms on .NET Framework (#362, real day of 14.12.2026). Version 1 of the file (`BinaryDayFormat` in the base package is its specification) is a little-endian header of 4,096 bytes (the magic number `89 4F 55 57 4C 46 0D 0A`, `u32` version 1, `u32` header length 4,096, `i32` date `yyyymmdd`, `i32` rounds, `i64` active and exempt counts, `i32` mask count and mask length 26, the `i64` offsets of the active list, the exempt list, the active index, the exempt index and the masks, the `i64` file length, at offset 96 the XXH128 checksum (seed 0, 16 bytes big-endian) of bytes [4096, end) followed by header bytes [0, 96), then zeros up to 4,095), then the active list, the exempt list (64 bytes per hash, sorted), the two indexes (65,536 little-endian `u32` bucket starts each) and the masks (26 ASCII bytes each). Version 1 is frozen once released: kept archives must stay readable, so a change is a new version number, which the built-in format recognizes next to version 1. It is about 5% smaller than the `.7z` (237.3 MB against 249.7 MB on 14.12.2026), no more: the hashes are random bytes and don't compress (GZip and Brotli images of the file were 236.9 and 237.0 MB, and GZip doubled the restore), so the format isn't compressed.
* The other built-in format, `WhiteListFlatFileMinistryArchiveFormat`, keeps the ministry's `.7z` as downloaded, which can be checked against its `.sha512sum` again at any time.
* **The ministry's originals**, opt-in: an app that wants the ministry's `.7z` as downloaded gives the refresher a second `IWhiteListFlatFileArchiveStore` (the DI package registers one on request; none by default). The refresher saves each verified `.7z` to it through `WhiteListFlatFileMinistryArchiveFormat`, unchanged, and keeps at most `MinistryArchiveMaxFiles` there, as it keeps `ColdCacheMaxFiles` in the cold cache. It never restores from it: restores always use the cold cache. The archive store contract stays keyed by day, one file per day in each store, and each store has its own directory and size limit. The originals take about 250 MB per day on top of the cold cache (about 487 MB per day in all instead of 237 MB). Few apps are expected to want them, since a faithful copy serves as evidence as well (**Evidence**, below). [#446](https://github.com/milten89/OpenUrzednik.NET/issues/446) implements it, including what a failed save to the second store does to the refresh.
* An app's own format implements the interface (a different container, encryption, its own compression). Its decode returns one of the two contents, so a day is still built and verified only by `WhiteListFlatFileDownloadClient` (`OpenArchiveAsync` for the `.7z`, `OpenBinaryAsync` for the binary file, which checks the header, the checksum, the counts, the sort order, the indexes and the masks); a third-party format never builds a `WhiteListFlatFileDay` itself.
* A format that changes later doesn't break the archives kept before: the built-in formats recognize their own bytes (the 7z signature, the binary file's magic number) and decode both, and a stored archive neither of them recognizes is a `SerializationError` from the restore.

**The contracts (both stores, the archive format and the retention policy) are frozen once released** (ADR-0029): a new capability is a new interface that the base package uses when `store is …`, as with the telemetry interfaces ([ADR-0025](0025-telemetry-abstractions-with-metrics.md)). The types the library creates (the day, the reader, the infos, the structs) are sealed classes, sealed records or structs, so they may gain members.

**The built-in stores:**

* `WhiteListFlatFileDiskStore` (options: directory, read method): a day is one binary day file, with one 64K-entry index of hash prefixes per list (256 KB each), read as a memory-mapped file (`System.IO.MemoryMappedFiles`, on every target). A lookup touches each list's index and one bucket of each list (about 3.6 KB in the active list); the operating system's page cache keeps the pages in use in memory and shares them between processes on the machine, without about 250 MB in each process's managed heap. #362 confirmed the choice on the real day of 14.12.2026: a warm lookup on .NET 10 takes about 250 ns for an exact hit, 370 ns for a miss and about 9 µs for 24 candidates, against 4 to 7 µs per lookup with `RandomAccess` reads of the same file and index; four processes share one 237 MB copy (Linux: 285.7 MB proportional set size in all), where the managed array takes about 1 GB (1,004.4 MB). On a cold page cache the first lookups of a mapped day fault in large parts of the file: on Linux (WSL 2, .NET 10) the median stays at 6.6 µs, but p99 reaches about 27 ms, against 0.78 ms with `RandomAccess` reads; #461's random-access hint on the mapping isn't adopted (**Performance profiles**, below). Its read method is the store's own option: the mapping, or `RandomAccess` reads of the same file with the prefix indexes in memory (on .NET 8 and later; netstandard2.0 reads through a `FileStream`, as the issue that adds it decides). Unset, it follows the profile of the `WhiteListFlatFileOptions` the store is given (the DI package passes them; a store built without DI takes them in its constructor), so the Memory profile reads and the others map. Its import takes the working file over by a rename, without copying, when both are on one volume (above); a day becomes visible by a rename. A day the directory already has stays, also when another process stores it during the import, so a stored (and possibly mapped) file is never replaced. The mapping is read through a pointer: the package's only unsafe code (`AllowUnsafeBlocks`), in one internal file that checks every range against the file's length before it makes a span. A stored file can change on disk after its import (another process, a failing disk, a bit flip), so the store checks each day's file in full, as `OpenBinaryAsync` does, once per process on its first mapping by `FindAsync` or `GetDayAsync`, reading it through the mapping (#497; about 0.1 s). The check runs per day: concurrent first lookups of a day share it, lookups of other days don't wait for it, a lookup of a day already mapped completes at once, and a caller that cancels stops waiting (the check stops when no caller waits for it any more). A damaged file is the check's error (a checksum mismatch, in most cases) for the lookup that finds it, logged as the Warning `StoredDayDamaged`, and the store's option `DamagedDay` decides what happens to it: `Keep` (the default) leaves it and returns the same error, without a new check, until the file changes (its length or last write time) or an import or a delete of the day resets it, so a good copy restored with the damaged file's length and last write time is checked again after `ImportAsync` or `DeleteDayAsync` (or a restart); `Remove` deletes the day as `DeleteDayAsync` does; `Quarantine` renames it to a hidden `.damaged-yyyyMMdd-<guid>.bin` file that the store never lists, reads or deletes, for the app to inspect and delete. After a removal or quarantine the day is missing (`NotFoundError`) until it is imported again. A rename or delete the file system refuses propagates as documented (**Local file-system failures**, above) and leaves the file in place; the next lookup of the day tries only the rename again, without a new check or log entry. A store disposed during a check makes the lookups waiting for it throw `ObjectDisposedException` and leaves a damaged file as it is. The check shows corruption, not a deliberate change (**Performance profiles**, below). Checks running on a day being deleted finish on it: the store unmaps a day only after them, and a file that Windows won't delete yet because another process maps it is deleted at a later refresh.
* `WhiteListFlatFileMemoryStore` (no options), opt-in: its import copies each list through the day's readers into a sorted `WhiteListFlatFileHash[]` and keeps the day's info; a lookup is a binary search over the array. A day takes about 250 MB of the managed heap in each process that uses the store, and the store loses its days when the process ends, so the refresher restores them from the archive store on the next refresh (from the default binary archive format, about 0.5 s on .NET 10). `HotCacheMaxDays` applies as to any store. It suits tests, short-lived processes, hosts without a persistent disk (preparing a day still needs about 0.5 GB of work space, above) and apps that want the lowest lookup latency and can spare the memory.
* `WhiteListFlatFileDiskArchiveStore` (options: directory, default a folder under the local application data, as above; `MaxTotalBytes`): one file per day, as the archive format encoded it.

**Performance profiles** (#464 measured the alternatives of every step on the real day of 14.12.2026, on Windows and in WSL 2; the run, with every table, is [`docs/benchmarks/2026-12-22-flat-file-alternatives/`](../benchmarks/2026-12-22-flat-file-alternatives/README.md)):

* `WhiteListFlatFileOptions.Profile`, of the enum `WhiteListFlatFileProfile`: `Balanced` (the default), `Memory` or `Speed`. A profile is a preset: it sets the defaults of the few options where speed costs memory or threads, and an app can still set each of them on its own (their names come with the issues below). A new profile value later is an additive change.
* Where one implementation of a step wins on both time and memory, every profile uses it and there is no option: the hash chain, the mask candidates' multi-buffer SHA-512 on one thread, the JSON decoder, the hex decoding, the writer, the lookup inside a prefix bucket, the hash comparisons and the sort check. Such a step may have one implementation per target when a benchmark shows the gain (for example a fused managed SHA-512 on netstandard2.0, `IncrementalHash` on .NET, multi-buffer SHA-512 with `Vector256` and `Vector512` on .NET 8 and later).
* The profiles differ only here:

  | | Memory | Balanced (default) | Speed |
  |---|---|---|---|
  | Mask candidates | one thread | one thread | spread over the cores |
  | Disk store | reads the day file with `RandomAccess`, the prefix indexes in memory | maps the day file | maps the day file |
  | Binary day file validation | one thread | the structural checks on a second thread | the structural checks on a second thread |
  | Decoding a `.7z` (every refresh) | one stream | one stream | a bounded pipeline: LZMA, the decoder and the writes on their own threads, the JSON's SHA-512 inline or on a thread of its own, whichever measures faster on each target (#487) |

* Measured on .NET 10 (Windows; whole checks in one process): one check takes 10.2 ms (Memory), 10.4 ms (Balanced) and 3.8 ms (Speed), against 65.6 ms before #464; with every core busy they do 860, 853 and 667 checks per second, against 58. Speed buys one check's latency with about a fifth of the throughput, so it suits an app that waits on one check at a time, and Balanced a server. The Memory store's working set is 73 MB against about 300 MB of shared, reclaimable pages for the mapped one, for about 127 µs more per check (24 lookups: 131 µs against 4 µs). A refresh takes 12.0 s (Memory, Balanced) or 11.3 s (Speed) and peaks at 106 to 150 MB with every profile.
* A Linux container limit charges the mapped day file's page cache to the container: with a limit that can't hold the day file next to the process (below about 320 MB), the mapped stores lose most of their lookup speed, and at 128 MiB or less only the Memory profile's file reads finish. A refresh needs a limit of at least 128 MiB with every profile. Windows keeps the mapping usable under a limit (about 700 thousand lookups per second at 64 MiB, against 2.4 million).
* #461's random-access hint (`madvise(MADV_RANDOM)`) isn't adopted: on a cold Linux cache it cuts the first lookup from 9.3 ms to 0.18 ms but raises the median from 3 µs to 341 µs, and Windows has no such hint for a mapped view.
* The LZMA decode is 10.9 s of a 12.2 s refresh (7-Zip's own decoder: 2.8 s). That gain belongs upstream, in SharpCompress (the maintainer's decision of 21.12.2026: no decoder of the library's own); [#488](https://github.com/milten89/OpenUrzednik.NET/issues/488) raises SharpCompress once a release has the faster decoder for every target.
* **`System.IO.Hashing`** (approved by the maintainer on 23.12.2026, for the measured gain): the binary day file's checksum is XXH128 instead of SHA-256. A validation takes 32 ms instead of 99 ms on .NET 10 and 69 ms instead of 103 ms on .NET Framework (the checksum alone: 33 ms instead of 123 ms, and 60 ms instead of 127 ms), on every refresh, every restore from the binary day file and every `OpenBinaryAsync`. This record is the ADR that ADR-0024 asks for any further package of the flat-file variant ("Any other third-party package needs its own ADR"), as a store package's ADR is for its store; ADR-0024's other rules stay. It is Microsoft's out-of-band package, allowed in `OpenUrzednik.MF.WhiteList.FlatFile` only, on every target, as an implementation on the 11.0 line (the latest 11.0.x patch; 10.0.16 was measured, and 11.0.1 is the first pin): that line has a net10.0 build without dependencies, and on netstandard2.0 it brings `System.Memory` and `System.Buffers` (4.6.x). The checksum is XXH128 with seed 0, its 16 bytes in big-endian order, the canonical form `System.IO.Hashing` writes ([`XxHash128`](https://learn.microsoft.com/dotnet/api/system.io.hashing.xxhash128)). It shows corruption, not a deliberate change: an unkeyed checksum stored in the file can be recomputed by whoever changes the file, whichever algorithm it uses, so SHA-256 gave no more protection there (**Evidence**, below). The 7z start header's CRC-32 uses the same package (`Crc32.HashToUInt32`) instead of a CRC of the package's own.
* Implementation, each in its own issue (sub-issues of #385): the hash chain [#477](https://github.com/milten89/OpenUrzednik.NET/issues/477), multi-buffer SHA-512 [#478](https://github.com/milten89/OpenUrzednik.NET/issues/478), the profile option and Speed's parallel mask candidates [#479](https://github.com/milten89/OpenUrzednik.NET/issues/479), the Memory profile's file reads [#480](https://github.com/milten89/OpenUrzednik.NET/issues/480), interpolation inside the bucket [#481](https://github.com/milten89/OpenUrzednik.NET/issues/481), the hex decoding [#482](https://github.com/milten89/OpenUrzednik.NET/issues/482), the JSON scanner [#483](https://github.com/milten89/OpenUrzednik.NET/issues/483), the writer's 1 MiB blocks [#484](https://github.com/milten89/OpenUrzednik.NET/issues/484), the validator's second thread and sort check [#485](https://github.com/milten89/OpenUrzednik.NET/issues/485), XXH128 [#486](https://github.com/milten89/OpenUrzednik.NET/issues/486), the Speed refresh pipeline [#487](https://github.com/milten89/OpenUrzednik.NET/issues/487) and the SharpCompress raise [#488](https://github.com/milten89/OpenUrzednik.NET/issues/488).

**Configuration:** each store has typed options of its own (a directory, a connection string, a bucket), never a property of `WhiteListFlatFileOptions`. As in the other DI packages, options are set through `Action<TOptions>` delegates, and an app that keeps them in configuration binds its own sections (for example `FlatFile`, `FlatFile:DiskStore`, `FlatFile:S3ArchiveStore`; the library defines no section path), so the DI package needs no configuration binder and stays AOT-safe. The DI package's `AddOpenUrzednikMFWhiteListFlatFile(Action<WhiteListFlatFileOptions>? configure = null)` and its keyed form `AddKeyedOpenUrzednikMFWhiteListFlatFile` (ADR-0024) register the verifier, the download client, the refresher and the disk stores, and return the download client's `IHttpClientBuilder`. Its other extensions of `IHttpClientBuilder` carry the package name, so they can't clash with another DI package's: `UseOpenUrzednikMFWhiteListFlatFileStore<TStore, TOptions>(Action<TOptions>? configure = null)` (and `UseOpenUrzednikMFWhiteListFlatFileStore<TStore>()` for a store without options, such as the in-memory one), `UseOpenUrzednikMFWhiteListFlatFileArchiveStore<TStore, TOptions>(Action<TOptions>? configure = null)`, `UseOpenUrzednikMFWhiteListFlatFileArchiveFormat<TFormat>()`, `UseOpenUrzednikMFWhiteListFlatFileRetentionPolicy<TPolicy>()` and `AddOpenUrzednikMFWhiteListFlatFileRejectionHandler()`; a store package needs no DI code of its own. The hosting package adds the daily run (`AddOpenUrzednikMFWhiteListFlatFileDailyRefresh()`), a `BackgroundService` of the .NET generic host, so it serves a worker service and an ASP.NET Core app alike: after publication, with retries and backoff, and at once on start when today is missing. Apps without a host (a cron job, a function) call `RefreshAsync` themselves.

**Evidence** (the project's reading of public sources, not legal advice): the result carries the file's date and the list that matched, not the hash: a hash can be recomputed by anyone from the date, NIP and account, so on its own it proves nothing. The law's test is objective: art. 117ba § 1 of the Tax Ordinance ([Dz.U. 2026 poz. 622](https://api.sejm.gov.pl/eli/acts/DU/2026/622/text.pdf)) asks whether the account was on the list on the day the transfer was ordered, and the tax office can check the list's 5-year history (art. 96b ust. 2 of the VAT act). The ministry's [FAQ](https://www.gov.pl/web/kas/pytania-i-odpowiedzi) says how a flat-file check is shown: recompute the hash of that day, NIP and account, check it against the flat file archived for that day, and record the check itself in the local system. A faithful copy of the day serves that as well as the original: the binary day file, with its checksum, holds the same hashes as the ministry's `.7z`, and the `.7z`'s `.sha512sum` lies inside the same unsigned archive, so it shows integrity, not authenticity. What matters is a faithful copy of each checked day, kept for about 5 years (art. 118 § 1 of the Tax Ordinance), and a record of each check, which the app keeps (the result gives it the file's date and the list that matched). The defaults keep 30 archives, as many as the ministry; keeping checked days longer is the app's choice (a larger `ColdCacheMaxFiles`, or an archive store of its own). From 01.01.2027 the CIT and PIT rule on costs no longer depends on the list ([Dz.U. 2026 poz. 1371](https://api.sejm.gov.pl/eli/acts/DU/2026/1371/text.pdf)); art. 117ba stays. The README quotes point 8 and the FAQ's answer, says this is the project's reading, and gives no legal advice (ADR-0023).

**Telemetry:** spans `mf_white_list_flat_file.download.download`, `.download.open_archive`, `.download.open_binary`, `.refresh.refresh`, `.refresh.restore`, `.refresh.import` (around a store's import, written by the refresher), `.check.nip_bank_account` and `.check.nip` (`<provider>.<area>.<operation>`, ADR-0025); the operation-duration metric (ADR-0025). Tags and log properties carry days, counts, sizes and outcomes, never an identifier or a hash.

### Consequences

* Good, because the default case is one line with DI, the disk stores need no package of their own, and a store with a dependency is one more package and one more line.
* Good, because stores only keep opaque 64-byte values, the day's info and archives: no parsing, no identifiers, no hashing to get wrong, and one set of contract tests proves every store behaves the same.
* Good, because the limits of days and files are set in one place and every store obeys them, a size limit means what its store needs, and archives can be kept beyond the ministry's 30 days.
* Good, because the cold cache keeps the binary day file by default: a restore takes about 0.5 s instead of about 22 s from the `.7z` (.NET 10) and needs no work space beyond the day file, and the file is 5% smaller. An app that wants the ministry's originals too adds a second archive store, and one with its own format changes one line, with any archive store.
* Bad, because the binary day file can't be checked against the ministry's `.sha512sum`, only against its own XXH128 checksum, and keeping the ministry's originals too roughly doubles the archive's disk use; neither checksum shows where a file came from, since the ministry's sits inside the same unsigned archive.
* Good, because a memory-mapped day gives lookups at about memory speed by default (about 250 ns for an exact hit on .NET 10), without a managed allocation per day, and processes share one copy; an app that can spare the memory switches to the in-memory store with one line.
* Bad, because the first lookups of a mapped day on a cold page cache are slow (p99 5 to 27 ms on Linux over two runs, .NET 8 and .NET 10) until the pages in use are cached; #464 found no hint that helps without hurting the median, so the tail stays, and the Memory profile's file reads avoid it.
* Good, because the profiles let one package serve a server, an app that waits on one check and a small container, and the steps that win on both axes need no option at all.
* Bad, because a profile adds threads (Balanced: one for the validation; Speed: the mask candidates over the cores and three for a refresh) and per-target code (managed SHA-512, multi-buffer SHA-512, hex decoders) that each need their own tests on every target.
* Bad, because the base package gets a second dependency, `System.IO.Hashing`, for about 70 ms per validation.
* Bad, because the in-memory store holds about 250 MB per day in each process and starts empty, so a process waits for a restore before its first check of the day.
* Good, because the refresh logic works without a host (a cron job, a timer), and memory stays bounded: by `HotCacheMaxDays` in daily use, plus each restored day until the next new day arrives.
* Good, because the base package's released 1.1 API needs no change.
* Bad, because the four contracts are frozen in their first release; a missed capability can only come as a new interface.
* Bad, because preparing a day needs disk space: the archive (about 250 MB) while it is unpacked and the working file (about 250 MB), which the disk store keeps; the defaults use about 0.5 GB hot and 7.5 GB cold (about 15 GB with the ministry's originals kept too).
* Bad, because a check costs a hash chain for the exact hash, and up to 23 more chains when the account isn't found at a bank with masks; the cost is the ministry's design. Before #464 the 24 chains took about 61 ms on .NET 10 (267 ms on .NET Framework); with the profiles' chains they take 10.3 ms on one thread with AVX-512 (15.2 ms with AVX2 only, 52 ms on .NET Framework) and 3.6 ms spread over the cores.

### Confirmation

* Known-answer tests of the hash chain with the ministry's 17 test pairs; fixtures with an unsorted list and a duplicate for the decoder; small 7z fixtures in the real format, built from the ministry's test JSON that goes with the pairs (`20191121.json` on its flat-file page), for the download client, the decoder and the AOT smoke app (ADR-0024). The download client is the package's only `*Client` type, so the architecture test that requires WireMock tests of every error path covers it, except the 200 with an empty answer: one archive is one answer, with no array that can be empty, so the client gets a `NoEmptyAnswer` entry with that reason; the verifier makes no HTTP call.
* Unit tests of the decoder, the hash struct, the readers, the checks and the refresher on streams, spans and `FakeTimeProvider`; the disk stores' tests on real temporary directories (rename, open files, a mapped day being deleted, retention and the size limit, a missing day, a stored file changed after its import with each `DamagedDay` value, concurrent and cancelled first lookups); the in-memory store runs the same hot-store contract suite.
* Unit tests of the default retention policy (a new newest day trims to `maxDays`, a restored older day and a refresh with nothing to import delete nothing, `maxDays = 1`, the added day is never returned) and of the refresher with a policy result that doesn't fit: the added day, unknown days and duplicates are skipped, `null` throws, and a failed delete keeps the import.
* The built-in stores', archive formats' and the refresher's tests on real temporary directories include a failing write (a read-only directory or a full-disk stand-in) and assert the exception type, that no partial file remains and that the stored days are unchanged; the hosting package's tests (#361) assert that it logs an `IOException` or `UnauthorizedAccessException` and tries again, and lets other exceptions through.
* One contract test suite for each store contract that every store in the repository runs, and one for the archive format: a round trip of encode and decode to the same day, a restore of archives kept in the other built-in format, and a damaged or unknown archive as an error. The refresher's tests (#446) show that a ministry archive store receives each `.7z` unchanged, that `MinistryArchiveMaxFiles` applies to it, and that a restore still reads the cold cache's binary day file.
* `IWhiteListFlatFileVerifier` carries `[CallerOnlyInterface]`, so `package_guard.py` accepts a CP0006 suppression on it (ADR-0029), `IWhiteListFlatFileStore` doesn't (`CallerOnlyInterfaceTest` fails if it does), and `IntegrityCheckFailedError`, `ChecksumMismatchError` and the flat file's subclasses pass `ErrorMetadataTest`.
* `tests/OpenUrzednik.Architecture.Tests` covers the new packages' public API; leak tests show no identifier or hash in logs, spans and errors, and `LeakTestsTest` is extended so it requires them for the verifier too (it finds only `*Client` types today).
* Every implementation per target and per profile passes the same tests (the hash chain's known answers, the multi-buffer lanes against the scalar chain, the decoder's and the validator's fixtures, the hot-store contract suite on both read methods); each implementing PR reports its benchmark against the run linked above.
* `System.IO.Hashing` (the binary day file's checksum and the 7z start header's CRC-32) is named only in the flat-file csproj's `OpenUrzednikAllowedPackageReferences` (the build's allow-list check fails it anywhere else in `src/`), and the `reviewer` agent flags it outside the flat-file package and the benchmarks.
* The `reviewer` agent flags a change to any of the four contracts, hashing or identifiers outside the base flat-file package, and a store package's dependency without its ADR (`.claude/agents/reviewer.md`).

## Pros and Cons of the Options

### Every store in a package of its own, the disk ones included

* Good, because the base package would hold no storage code.
* Bad, because every app would install more packages before its first check, for stores without dependencies. Testability isn't a reason either: the disk code is tested on real temporary directories and the rest on streams, without a file-system abstraction such as `System.IO.Abstractions` (a third-party dependency ADR-0024 would have to approve, whose mocks don't reproduce renames over open files).

### Public abstract base classes for stores

* Good, because a later version could add `virtual` members with a default body.
* Bad, because the repository already grows frozen contracts through new interfaces checked with `is` (ADR-0025), and a base class would take a store's only base type.

### A raw `Stream` of a binary format for the import

* Good, because the contract would be one stream.
* Bad, because every store would parse the format, could get the 64-byte framing wrong, and couldn't read a list twice, in parallel or from a position.

### `ReadOnlyMemory<byte>` for a hash

* Good, because it needs no new type.
* Bad, because its length isn't part of the type, so every store must check it, and comparisons and the sort order are left to each store.

### Thrown exceptions for store failures

* Good, because the contracts would be simpler.
* Bad, because a network store's failures are expected failures that ADR-0031 returns as results, and the verifier couldn't map unknown exceptions without `catch (Exception)`, which the code rules forbid.

### A Core condition type for local storage failures

* Good, because the store contracts would return every failure as a result, with no exception for the disk stores.
* Bad, because a full disk or a missing permission isn't an expected failure of normal execution in ADR-0031's sense: the caller can't handle it in code, the app's own exception handling (log, alert, fail the request) already covers it, and .NET's file APIs throw for it too.
* Bad, because every method that touches the work directory would need a catch and a mapping, and the type would stay in Core's error contract for good.

### Retention as each store's own option

* Good, because the hot contract would have three methods instead of five.
* Bad, because each store would be configured separately and could disagree, and the archive limits would still need a central place.

### A fixed retention rule in the refresher

* Good, because it would need no fourth frozen contract.
* Bad, because apps that audit past days have different needs (keep restored days for a week, keep month ends), and with a fixed rule they could only run a second hot store and refresher for that; the policy keeps one store for every use.

### A central size limit

* Good, because one more limit would sit with the others.
* Bad, because what a size limit means depends on the store (a disk quota, a bucket's cost, a database that limits itself), and some stores already enforce one natively (an S3 lifecycle rule), so a central byte count would duplicate or contradict them. The archive sizes `ListAsync` reports are for telemetry and the stores' own limits.

### The stores as properties of the flat-file options

* Good, because the code would configure everything on one object.
* Bad, because an options class is data bound from configuration, and the binder creates only non-abstract types with a public parameterless constructor ([Options pattern in .NET](https://learn.microsoft.com/dotnet/core/extensions/options#bind-hierarchical-configuration)), so an abstract store property can't be bound. A store is a service with dependencies, a lifetime and disposal; DI registers it, and nested configuration sections already keep the settings in one place.

### A universal provider name and connection string

* Good, because an app could switch stores by configuration alone.
* Bad, because a string isn't enough for every store (a loose settings dictionary would follow), a typo shows only at runtime, and every store an app may switch to still has to be referenced and registered in code. It can be added to the DI package later without touching the contracts.

### All mask candidates in one store call

* Good, because a virtual account would take one store call.
* Bad, because the verifier can't tell a virtual account before the lookup, so every account at a bank with masks would cost up to 24 chains instead of one.

### Other cold-cache formats

* Always the ministry's `.7z`: good, because it keeps the ministry's original bytes and needs no extension point; bad, because every restore pays the LZMA decode and the JSON parse, and an app that wants its own container couldn't have one.
* The ministry's `.7z` as the default of the two-way format: bad, because a restore takes 22,430.7 ms against 548.3 ms from the binary day file on .NET 10 (35,217.6 against 839.5 ms on .NET Framework) and needs about 487 MB of work space against 237 MB, for an original whose checksum sits inside the same unsigned archive; a faithful copy serves the evidence as well (**Evidence**, above). The original stays available through an optional second archive store.
* A compressed binary day file (GZip, Brotli): bad, because the hashes are random bytes, so the images were 236.9 and 237.0 MB against 237.3 MB, and GZip doubled the restore (1,325.1 ms).
* A transform inside each archive store: bad, because where an archive is kept and what it contains would be tied together, so the binary format on S3 would need its own S3 store.
* A one-way hook before saving (a `Func<Stream, Stream>`): bad, because a restore couldn't turn the kept bytes back into something the download client can open.

### The matched hash in the result

* Good, because an app could store it.
* Bad, because a hash can be recomputed from the date, NIP and account and proves nothing on its own; the day's file does, as the ministry's FAQ recomputes the hash against it, and keeping a copy of it is the cold cache's job.

### The scheduled refresh in the DI package

* Good, because one package fewer.
* Bad, because every app with DI would get `Microsoft.Extensions.Hosting.Abstractions`, and apps without a host (a cron job, a function) would get no robust refresh; the logic belongs in the base package and the scheduling in a thin package.

### An in-memory array as the default, file reads, loading into managed memory, a folder per prefix, or SQLite in the base package

* An in-memory array as the default: bad, because about 250 MB per day in every app's memory is too much as a default. It is kept as the opt-in `WhiteListFlatFileMemoryStore`, for the cases above.
* File reads of the binary file (`RandomAccess`): good, because nothing is mapped, and on a cold page cache its tail is short (p99 0.78 ms on Linux, .NET 10); bad, because each lookup is a system call and a copy, where a mapped file reads cached pages directly: 4,099 to 7,207 ns for a warm exact lookup on .NET 10 against 247 to 370 ns mapped, and 158,865 ns for 24 candidates against 9,010 ns.
* Loading a day into managed memory on request: bad, because it puts about 250 MB per day on the managed heap of every process and adds an option, where the page cache keeps the pages in use and shares them between processes (four processes: 1,004.4 MB against 285.7 MB of proportional set size on Linux).
* A folder per prefix: bad, because thousands of files per day are slow to write and delete.
* SQLite in the base package: bad, because it brings a native library per platform and a dependency every app would get. #362 measured it as a store too (Microsoft.Data.Sqlite, one `WITHOUT ROWID` table per list with a `BLOB` key): the import took 5.8 s and allocated 918 MB (.NET 10), the day took 297.3 MB on disk against 237.3 MB, and a warm exact hit took 24,681 ns against 247 ns mapped, about 100 times slower (a miss 48,419 against 370 ns). No SQLite store package is planned; the hot store contract still lets an app write one.

### SHA-256 or SHA-512 for the binary day file

* Good, because both are in the BCL on every target, so the base package needs no second dependency.
* Bad, because a validation takes 99 to 142 ms with SHA-256 (SHA-512: 283 to 345 ms) against 32 ms with XXH128 on .NET 10, on every refresh and restore, and a cryptographic hash buys nothing here: the checksum sits unkeyed in the file it checks, so it can only show corruption.

### One implementation for every app

* Good, because it needs no option and fewer code paths.
* Bad, because the measured trade-offs are real: spreading the mask candidates over the cores cuts one check's latency 2.7 times but costs a fifth of the throughput, and mapping the day file is fastest but needs a container limit that holds it. No single choice fits a server, an app that waits on one check and a small container.

### Separate options only, without profiles

* Good, because nothing would be preset.
* Bad, because an app would have to know four options and how they interact (threads for the candidates, the store's read method, the validator's thread, the refresh pipeline) to get a consistent setup; a profile sets them together, and each stays settable.

## More Information

* Readiness checklist (ADR-0016) for the flat file, beyond what ADR-0023 covers for the API: transport and authentication (HTTPS GET of a public file, none); quota (a download limit, lifted about midnight, point 7); test environment (none, only the 17 test pairs and their test JSON, so fixtures are built from that JSON); personal data (none in the file; the hashes are pseudonymous, so they are never logged); legal basis for automated access (art. 96b ust. 2 of the VAT act, as for the API, ADR-0023; the ministry points bulk checks to the flat file); terms and attribution (as for the API, ADR-0023); legal meaning (point 8; the proof the ministry's FAQ describes, **Evidence** above); extra dependencies (SharpCompress, ADR-0024; `System.IO.Hashing`, **Performance profiles** above; `Microsoft.Extensions.Hosting.Abstractions` in the hosting package).
* Measurements: the archive of 20.11.2026; the hash chain measured with a stopwatch on .NET 10.0.15 and .NET Framework 4.8. #362 measured the stores, the import, the restore and the pipeline on the real file of 14.12.2026 (below).
* Implementation: [#320](https://github.com/milten89/OpenUrzednik.NET/issues/320) (package skeleton), [#321](https://github.com/milten89/OpenUrzednik.NET/issues/321) (`IntegrityCheckFailedError`, `ChecksumMismatchError` and the streaming method of the shared HTTP layer), [#448](https://github.com/milten89/OpenUrzednik.NET/issues/448) (the day types, the binary day file and the JSON decoder), [#449](https://github.com/milten89/OpenUrzednik.NET/issues/449) (reading the 7z archive), [#450](https://github.com/milten89/OpenUrzednik.NET/issues/450) (the download client), [#322](https://github.com/milten89/OpenUrzednik.NET/issues/322) (the checks, the disk store), [#323](https://github.com/milten89/OpenUrzednik.NET/issues/323) (legal and usage documentation), [#360](https://github.com/milten89/OpenUrzednik.NET/issues/360) (DI package), [#361](https://github.com/milten89/OpenUrzednik.NET/issues/361) (the hosting package), all in milestone 2.0.0. Their bodies are updated to this record when it is accepted.
* [#362](https://github.com/milten89/OpenUrzednik.NET/issues/362) benchmarked the disk store's read method, the in-memory store (the upper bound), a SQLite store, the restore from both built-in archive formats and the pipeline's components before #322. The run, with the environment, the commands and the tables, is [`docs/benchmarks/2026-12-14-flat-file-storage/`](../benchmarks/2026-12-14-flat-file-storage/README.md): the real day of 14.12.2026 (3,349,272 active and 349,067 exempt hashes, 1,510 masks), Windows 11 on 24 logical processors with .NET 10, .NET 11 and .NET Framework 4.8, and Ubuntu 26.04 in WSL 2 with .NET 10 and .NET 8 for the scenarios. In short (.NET 10, warm unless stated):
  * Lookup (65,536 different hashes per case, rerun of 20.12.2026): memory-mapped 247 ns (exact hit), 370 ns (miss), about 9 µs (24 candidates); `RandomAccess` 4 to 7 µs per lookup; managed array 194 ns, 257 ns, about 6 µs; SQLite 25 µs, 48 µs, 0.4 to 1.2 ms. On .NET Framework the mapped file takes 371 ns, 620 ns and about 15 µs.
  * Memory, four processes on one day: one shared 237 MB copy mapped (285.7 MB proportional set size in all on Linux) against about 1 GB with the managed array (1,004.4 MB).
  * Cold page cache (Linux, `--drop-caches`): memory-mapped median 6.6 µs, p99 26.8 ms, first lookup 17.9 ms on .NET 10 (p99 5.0 ms on .NET 8, the same machine: the tail varies from run to run); `RandomAccess` median 478 µs, p99 0.78 ms (#461).
  * Import of a verified day file: disk store by rename 1 ms, by copy 82 ms; managed array 157 ms; SQLite 5.8 s, 918 MB allocated, 297.3 MB on disk.
  * Restore: from the binary day file 0.55 s (237.3 MB), from the `.7z` 22.4 s (249.7 MB); GZip and Brotli images of the binary file save under 0.5 MB. End to end in a fresh process, a restore from the `.7z` peaks at about 145 MB of working set and 487 MB of work space, from the binary day file at about 56 MB and 237 MB.
  * Components: the JSON decoder takes 701 ms with a 256 KiB buffer against 993 ms with the former 64 KiB default ([#463](https://github.com/milten89/OpenUrzednik.NET/issues/463)); the 7z decode takes 12.3 s with a 1 MiB file buffer and a 256 KiB SharpCompress buffer against 20.7 s as the package opened it before ([#462](https://github.com/milten89/OpenUrzednik.NET/issues/462)); hex decoding 10 ns per hash through the BCL, 886 ns through the polyfill on .NET Framework; the validator 256 ms per day. The code defaults changed in those issues, not in #362.
  * .NET 11 runs the `net10.0` build at about the same speed (mapped exact hit 41.5 ns; restore 547.7 ms); .NET Framework 4.7.2, 4.8 and 4.8.1 run the same installed runtime and agree within their error.
* [#445](https://github.com/milten89/OpenUrzednik.NET/issues/445) revisits the discarded options above once #362's numbers and #322's implementation are in (maintainer's request of 11.12.2026); some may become options.
* [#464](https://github.com/milten89/OpenUrzednik.NET/issues/464) benchmarked the alternatives of every step for the performance profiles: the run is [`docs/benchmarks/2026-12-22-flat-file-alternatives/`](../benchmarks/2026-12-22-flat-file-alternatives/README.md) (BenchmarkDotNet on Windows 11 with .NET 10, .NET 8, .NET 11 and .NET Framework 4.8; scenarios for whole checks, memory limits and a cold cache on Windows and in WSL 2 with .NET 10 and .NET 8).
* Accepted after `release/1.1` shipped, so it ships with the flat-file code in 2.0.0 (1.2.0 was skipped) and can be corrected in place until `release/2.0` is cut (ADR-0022).

### Corrections before release

* 2026-12-12 · #321 · The binary day file has one 64K-entry prefix index per list (256 KB each), after the two lists, and keeps the masks in a section of their own instead of the header: a lookup searches both lists, so each needs its own index.
* 2026-12-12 · #321 · The download client is exempt from the WireMock test of a 200 with an empty answer: one archive is one answer, with no array that can be empty.
* 2026-12-12 · #321 · The download errors are named `WhiteListFlatFileNotPublishedError`, `WhiteListFlatFileExpiredError` (both with `Date`) and `WhiteListFlatFileRateLimitExceededError` (with `RetryAfterEstimated`); `OpenArchiveAsync` and `OpenBinaryAsync` take the expected `DateTime date`, as `DownloadAsync` does, so they can reject a file of another day.
* 2026-12-12 · #321 · `IOException` and `UnauthorizedAccessException` from the work directory and from the streaming method's destination propagate as documented exceptions, not results: they come from the app's file system, not the transport or the data.
* 2026-12-12 · #321 · `IntegrityCheckFailedError` carries no details; the new Core `ChecksumMismatchError : IntegrityCheckFailedError` carries the algorithm and both checksums, `WhiteListFlatFileChecksumMismatchError` derives from it, and the other five flat-file errors carry typed details of their own (#448) instead of strings in shared `expected`/`actual` keys (maintainer's decision of 12.12.2026).
* 2026-12-12 · #321 · The implementation of #321 is split into #321, #448, #449 and #450 (maintainer's decision of 12.12.2026); the `Range` check moves to #450.
* 2026-12-12 · #448 · The details of the five flat-file errors besides the checksum mismatch are settled (above): none for the missing checksum, both dates, the header field or section (also a prefix index or the masks that don't match the file, which `OpenBinaryAsync` now checks too), the counts and both lengths, and the list (the public enum `WhiteListFlatFileList`, added now for the error and later used by `WhiteListFlatFileMatch`) with the position. The binary day file's version 1 layout is recorded in the binary-format bullet and frozen once released. `WhiteListFlatFileHash` keeps its bytes as eight big-endian `ulong`s, so equality and order are the same integer comparisons on every target, and the reader decodes each hash from its read-ahead buffer instead of casting the file's bytes, which an async read into `Memory<WhiteListFlatFileHash>` can't do without unsafe code. Disposing a day never throws: a working file the operating system won't delete yet stays for a later clean-up.
* 2026-12-13 · #449 · The 7z fixtures are built from the ministry's own test JSON, `20191121.json` (its hashes match 14 of the 17 test pairs directly; the other three are accounts of the bank its one mask covers), instead of from hashes computed here, and the context and the readiness checklist now name that JSON; the page's newer copy of it, `20260930.json`, has the same lists under the header date `20260907`, which is the wrong header date mentioned above.
* 2026-12-13 · #449 · A `.sha512sum` entry that is empty, longer than 1 KiB or holds no checksum is the new `WhiteListFlatFileChecksumInvalidError` (no details), so `WhiteListFlatFileChecksumMissingError` means only that the entry is missing; seven flat-file errors in all, of which only these two carry no details (maintainer's decision of 13.12.2026).
* 2026-12-13 · #450 · A 404 of the download is read by the requested day `d` and today `t` in Warsaw: `d ≥ t` (today or tomorrow) is `WhiteListFlatFileNotPublishedError`, `d < t − 30` days `WhiteListFlatFileExpiredError`, and a day in between, which the ministry should still have, the plain `HttpNotFoundError` (above; maintainer's decision of 13.12.2026).
* 2026-12-14 · #450 · The real host supports `Range` (above); resuming a broken download moves to [#457](https://github.com/milten89/OpenUrzednik.NET/issues/457).
* 2026-12-14 · #451 · Failures of the app's own file system stay documented exceptions in every type of the base package that touches the work directory or a built-in store's files, as in the download client (the new **Local file-system failures** paragraph; the store contracts, the reader, the refresher and Confirmation follow it); library code cleans up and rethrows, only the hosting package handles them, a store package that keeps its data elsewhere still returns results, and a Core condition type for them is a rejected option (maintainer's decision of 14.12.2026).
* 2026-12-14 · #362 · The disk store's read method stays memory-mapped with one prefix index per list: #362's numbers confirm it (warm .NET 10: about 250 ns for an exact hit, 370 ns for a miss, about 9 µs for 24 candidates, against 4 to 7 µs with `RandomAccess`; one shared 237 MB copy for four processes against about 1 GB with the managed array). The cold-cache tail (p99 5 to 27 ms on Linux over two runs) is recorded, with [#461](https://github.com/milten89/OpenUrzednik.NET/issues/461) as its follow-up (maintainer's decision of 14.12.2026).
* 2026-12-14 · #362 · A SQLite store package is dropped from the plans (import 5.8 s and 918 MB allocated, 297 MB on disk, an exact hit about 100 times slower than the mapped file); the Packages table no longer lists `.Sqlite`, and the hot store contract still lets an app write one (maintainer's decision of 14.12.2026).
* 2026-12-14 · #362 · The cold cache's default format is the library's binary day file, no longer the ministry's `.7z` (restore 0.55 s against 22.4 s, 237.3 MB against 249.7 MB; GZip and Brotli save nothing); the `.7z` stays the other built-in format. An app that wants the ministry's original `.7z` as well gives the refresher an optional second archive store, limited by the new `WhiteListFlatFileOptions.MinistryArchiveMaxFiles`. The archive store contract stays keyed by day: a second store, rather than a kind parameter on the frozen contract, because few apps need the originals as evidence. Restores always use the cold cache. It is implemented in #446; this correction changes no code (maintainer's decisions of 14.12.2026 and 20.12.2026).
* 2026-12-14 · #362 · **Evidence** no longer presents the kept `.7z` as the evidence: the law's test is objective (art. 117ba § 1 of the Tax Ordinance; the list's 5-year history, art. 96b ust. 2 of the VAT act), the ministry's FAQ shows a flat-file check by recomputing the hash against the flat file archived for that day plus a record of the check in the local system, and a faithful copy (the binary day file with its SHA-256) serves that as well as the original `.7z`, whose `.sha512sum` sits inside the same unsigned archive. What matters is a faithful copy of each checked day for about 5 years (art. 118 § 1) and a record of each check; from 01.01.2027 the CIT and PIT cost rule no longer depends on the list (Dz.U. 2026 poz. 1371), while art. 117ba stays. Marked as the project's reading of public sources, not legal advice; the context, the readiness checklist, the consequences and the discarded options follow it (maintainer's decision of 14.12.2026).
* 2026-12-14 · #362 · The component results call for new defaults, each in its own issue, with no code change here: a 256 KiB read buffer for the JSON decoder ([#463](https://github.com/milten89/OpenUrzednik.NET/issues/463)), a 1 MiB archive file buffer with a 256 KiB SharpCompress buffer for the 7z decode ([#462](https://github.com/milten89/OpenUrzednik.NET/issues/462)), a 256 KiB buffer for the hash reader ([#466](https://github.com/milten89/OpenUrzednik.NET/issues/466)), and a random-access hint for the mapped day file (#461). More Information summarizes the run and links it (maintainer's decision of 14.12.2026).
* 2026-12-23 · #464 · Three performance profiles (Memory, Balanced by default, Speed) in `WhiteListFlatFileOptions.Profile`, as presets of the few options where speed costs memory or threads; every other step takes the implementation that wins on both axes, per target where it pays. The binary day file's checksum becomes XXH128 through `System.IO.Hashing`, approved for the base package; #461's random-access hint isn't adopted. New decision driver, considered option, consequences, confirmation and rejected options; follow-up issues #477 to #488 (maintainer's decisions of 23.12.2026).
* 2026-12-23 · #322 · Unsafe code is allowed in the flat-file package for the disk store's mapped lookup, confined to one internal file that bounds-checks every range against the file's length (maintainer's decision of 23.12.2026).
* 2026-12-23 · #322 · `DeleteDayAsync` of a day the store doesn't have returns `NotFoundError` (two processes sharing a directory can both delete a day; the second treats it as deleted), and `FindAsync` with an empty list of hashes throws `ArgumentException` synchronously, documented with `<exception>` (maintainer's decisions of 23.12.2026).
* 2026-12-23 · #322 · The hash chain's speed is shown by a benchmark in the PR, not by a timed test (maintainer's decision of 23.12.2026).
* 2026-12-23 · #322 · The verifier checks only an account's format (26 digits), not its NRB check digits: the three test pairs at bank `10205561` fail them but are on the ministry's test list through its mask (maintainer's decision of 23.12.2026).
* 2026-12-23 · #322 · Importing a day a store already has keeps the stored day and returns success, in both built-in stores and in the store contract; the disk store never replaces a stored file, so no process misses a day during an import (maintainer's decision of 23.12.2026). A deleted day's file is renamed to a hidden `.deleted-…` name first; the hidden files of deleted days that couldn't be deleted yet are removed by the next `ListDaysAsync` (which the refresher calls), and a crashed import's `.import-…` files are left alone, since another process may be importing.
* 2026-12-23 · #492 · The verifier is a caller-only interface by its `[CallerOnlyInterface]` mark, not by a name rule hard-coded in `package_guard.py`; the compatibility policy it follows is now ADR-0029, which supersedes ADR-0011.
* 2026-12-24 · #497 · The disk store checks each stored day file in full once per process on its first mapping, asynchronously and per day, so other days don't wait; the new `WhiteListFlatFileDiskStoreOptions.DamagedDay` (`Keep` by default, `Remove`, `Quarantine`) decides what happens to a damaged one; `DownloadAsync` and `OpenArchiveAsync` check the written file before they return the day; the disk store's constructor takes an optional `OpenUrzednikTelemetry` for the new Warning `StoredDayDamaged` (2005); a rename or delete of a damaged file that the file system refuses propagates, as every local file-system failure does, and the next lookup tries only the rename again; an import or a delete of a day forgets a damage kept for it (maintainer's decisions of 24.12.2026).
* 2026-12-25 · #507 · The default directories are joined with `Path.Join` (`Path.Combine` is banned, ADR-0030), and a machine without a local application data folder fails in the constructor with `InvalidOperationException` instead of a default relative to the working directory.
* 2026-12-25 · #511 · `System.IO.Hashing` comes into the base package now, ahead of #486's XXH128, for the 7z start header's CRC-32 (`Crc32.HashToUInt32`) in place of the package's own bitwise CRC-32: the maintainer bans hand-written copies of library code (maintainer's decision of 25.12.2026). SharpCompress's `Crc32Stream` isn't used: the package takes only its archive read API (ADR-0024).
* 2026-12-26 · #526 · 1.2.0 was skipped: the flat-file code ships in 2.0.0, so the record stays correctable until `release/2.0` is cut, and its implementation issues are in milestone 2.0.0.
* 2026-12-26 · #528 · `System.IO.Hashing` is on the 11.0 line (11.0.1) instead of the 10.0 line: the 10.0 line was kept only for its net8.0 build, and 2.0 drops the net8.0 target (#286). 11.0's netstandard2.0 dependencies are the same as 10.0.16's (`System.Buffers` 4.6.1, `System.Memory` 4.6.3), and it adds `Crc32ParameterSet.Crc32C`, which #505 measures.
* 2026-12-26 · #285 · Citations of ADR-0002 and ADR-0021 point to [ADR-0031](0031-result-pattern-and-error-details-without-the-obsolete-http-members.md), which supersedes both and restates their rules; no rule changes.
* 2026-12-26 · #462, #463, #466 · the larger defaults landed: a 256 KiB JSON decoder buffer, a 1 MiB archive file buffer with a 256 KiB SharpCompress buffer, and a 256 KiB hash reader buffer; the measurements above are of the earlier defaults.

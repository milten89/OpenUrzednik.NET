namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The ids of the log events the MF White List flat-file package and its hosting package (<c>OpenUrzednik.MF.WhiteList.FlatFile.Hosting</c>,
/// 2007–2010 and 2012–2016) write (ADR-0025). Each event's name is the name of its constant,
/// e.g. <c>EventId(1001, "RequestTimedOut")</c> in Microsoft.Extensions.Logging.
/// </summary>
/// <remarks>
/// The ids are part of the telemetry contract: within a major version an id is never renumbered or reused. 1xxx are HTTP events (the
/// download of an archive), 2xxx flat-file-specific ones. Filter by id rather than by message text, which may change. No event carries a
/// hash or an identifier: the request paths hold only the day (<c>yyyyMMdd.7z</c>).
/// </remarks>
public static class WhiteListFlatFileLogEvents
{
    /// <summary>A download timed out (the options' <see cref="WhiteListFlatFileOptions.Timeout"/>, <see cref="HttpClient.Timeout"/> or a resilience handler's timeout). Warning.</summary>
    public const int RequestTimedOut = 1001;

    /// <summary>The flat-file host could not be reached (DNS, TLS or connection failure, or a broken body read). Warning.</summary>
    public const int ConnectionFailed = 1002;

    /// <summary>A resilience handler rejected the request (open circuit breaker, rate limiter). Warning.</summary>
    public const int RequestRejected = 1003;

    /// <summary>
    /// The host returned 404 for a day of the last 30 days, which it should still have. Debug. A 404 of a day not published yet or
    /// older than 30 days writes <see cref="ErrorResponse"/> instead.
    /// </summary>
    public const int NotFound = 1101;

    /// <summary>The host returned 400. Warning.</summary>
    public const int BadRequest = 1102;

    /// <summary>The host returned 401 or 403. Warning.</summary>
    public const int Unauthorized = 1103;

    /// <summary>The host returned 408. Warning.</summary>
    public const int RequestTimeoutStatus = 1104;

    /// <summary>
    /// The host returned 429. Warning. Mirrored for completeness: the flat-file error mapping handles every 429 and writes
    /// <see cref="ErrorResponse"/> instead, so the package doesn't write it today.
    /// </summary>
    public const int RateLimited = 1105;

    /// <summary>The host returned a 5xx status. Warning.</summary>
    public const int ServiceUnavailable = 1106;

    /// <summary>The host returned another non-success status. Warning.</summary>
    public const int UnexpectedStatus = 1107;

    /// <summary>
    /// The flat-file error mapping turned a response into one of the provider's error types: a 404 of a day not published yet
    /// (<see cref="WhiteListFlatFileNotPublishedError"/>) or older than 30 days (<see cref="WhiteListFlatFileExpiredError"/>), or a 429
    /// (<see cref="WhiteListFlatFileRateLimitExceededError"/>). Warning.
    /// </summary>
    public const int ErrorResponse = 1108;

    /// <summary>The body of an error response could not be read. Debug.</summary>
    public const int ErrorBodyUnreadable = 1109;

    /// <summary>
    /// A success response had no body or a <see langword="null"/> payload. Error. Mirrored for completeness: an archive isn't JSON, so
    /// the package doesn't write it today (an empty archive is rejected as <see cref="FileRejected"/>).
    /// </summary>
    public const int EmptyResponse = 1201;

    /// <summary>
    /// A success response was not valid JSON for the expected payload. Error. Mirrored for completeness: an archive isn't JSON, so the
    /// package doesn't write it today (its JSON entry is checked after the download, <see cref="FileRejected"/>).
    /// </summary>
    public const int DeserializationFailed = 1202;

    /// <summary>A download was longer than the archive limit (1 GiB), or its compressed body couldn't be decompressed. Error.</summary>
    public const int DecodingFailed = 1203;

    /// <summary>
    /// The arguments failed validation: a day after tomorrow for a download (no request was sent), or an invalid NIP or account for a
    /// check (the hot store wasn't asked). Debug.
    /// </summary>
    public const int ValidationFailed = 2001;

    /// <summary>
    /// A downloaded or opened archive, or an opened binary day file, failed a check: it can't be read, it holds another day, a checksum,
    /// a count or the sort order doesn't match, or it breaks a limit. Warning. Only the operation, the day and the error code are logged.
    /// </summary>
    public const int FileRejected = 2002;

    /// <summary>
    /// A check asked for a day the hot store doesn't have (<see cref="WhiteListFlatFileDayNotFoundError"/>): import or restore it first.
    /// Warning. Only the operation and the day are logged.
    /// </summary>
    public const int DayNotFound = 2003;

    /// <summary>
    /// The hot store returned an error to a check, or gave back a day's info that doesn't fit it (another day, a number of rounds or a
    /// mask out of the file's limits). Warning. Only the operation, the day and the error code are logged.
    /// </summary>
    public const int StoreFailed = 2004;

    /// <summary>
    /// <see cref="WhiteListFlatFileDiskStore"/> found a stored day file damaged: when it first mapped it, the file failed its check (the
    /// header, the length against the counts, the header's checksum of the header and the block table, the masks with their blocks, or
    /// the zeros before the table), and then only the day, the error code and the store's <see cref="WhiteListFlatFileDiskStoreOptions.DamagedDay"/> handling
    /// are logged; or a lookup found a prefix index that doesn't fit its list (#560), logged with the same properties once per opened
    /// file; or a lookup found a 4 KiB block that doesn't match the block table (#506), logged once per block with the day, the
    /// block's offset and the handling. Warning.
    /// </summary>
    public const int StoredDayDamaged = 2005;

    /// <summary>
    /// <see cref="WhiteListFlatFileRefresher"/> found a day's archive in the archive store damaged (it fails its check, or the archive
    /// format doesn't recognize it) and handled it as <see cref="WhiteListFlatFileOptions.DamagedArchive"/> says: it replaced the archive
    /// with a checked download, restored the day from its previous archive, or restored it from the ministry archive store's original
    /// (#628). Warning. Only the day, the damaged archive's error code and where the day came from (<c>download</c>,
    /// <c>previous_archive</c> or <c>ministry_archive</c>) are logged.
    /// </summary>
    public const int ArchiveDamaged = 2006;

    /// <summary>
    /// The daily refresh of the hosting package (<c>OpenUrzednik.MF.WhiteList.FlatFile.Hosting</c>) brought a day into the hot store, or
    /// found it there. Information. Only the day, the attempt, where the day came from (<c>hot_store</c>, <c>archive</c>,
    /// <c>download</c>, <c>previous_archive</c> or <c>ministry_archive</c>), the day's numbers of active and exempt entries and the number of days the limits
    /// deleted are logged.
    /// </summary>
    public const int RefreshSucceeded = 2007;

    /// <summary>
    /// An attempt of the daily refresh returned an error (e.g. the day isn't published yet); the refresh tries again. Warning. Only the
    /// day, the attempt, the error code and the time of the next attempt (UTC) are logged.
    /// </summary>
    public const int RefreshAttemptFailed = 2008;

    /// <summary>
    /// An attempt of the daily refresh failed on the local file system (an <see cref="IOException"/> or an
    /// <see cref="UnauthorizedAccessException"/>, e.g. a full disk); the refresh tries again. Warning, with the exception. Only the day,
    /// the attempt and the time of the next attempt (UTC) are logged besides it.
    /// </summary>
    public const int RefreshFileSystemFailed = 2009;

    /// <summary>
    /// The daily refresh used up its attempts for a day without bringing the day in; it tries again at the next day's refresh time.
    /// Error. Only the day, the number of attempts and the time of the next attempt (UTC) are logged.
    /// </summary>
    public const int RefreshGaveUp = 2010;

    /// <summary>
    /// <see cref="WhiteListFlatFileRefresher"/> imported a day with damaged blocks (#553): a day more than 30 days back, which the
    /// ministry no longer keeps, whose archive failed its check and <see cref="WhiteListFlatFileOptions.DamagedArchive"/>'s handling
    /// didn't replace it (there was no previous archive, or it couldn't be opened or failed its check too, and no original in the
    /// ministry archive store restored the day), the archive (else the previous one) only on
    /// blocks of its lists and prefix indexes, so the lookups that read them fail
    /// (<see cref="WhiteListFlatFileRefreshResult.DamagedBlockCount"/>). Warning. Only the day, where the day came from (<c>archive</c>
    /// or <c>previous_archive</c>) and the number of damaged blocks are logged.
    /// </summary>
    public const int DamagedDayImported = 2011;

    /// <summary>
    /// The automatic repair of the hosting package (<c>OpenUrzednik.MF.WhiteList.FlatFile.Hosting</c>) replaced a day the hot store reported
    /// as damaged (#554). Information. Only the day, the attempt, where the day came from (<c>archive</c>, <c>download</c>,
    /// <c>previous_archive</c> or <c>ministry_archive</c>) and the day's numbers of active and exempt entries are logged.
    /// </summary>
    public const int RepairSucceeded = 2012;

    /// <summary>
    /// An attempt of the automatic repair returned an error; the hot store keeps the damaged day, unless the swap lost it
    /// (<see cref="RepairDayMissing"/>). Warning. Only the day, the attempt, the error code and the time of the next attempt (UTC;
    /// <c>none</c> after the last one) are logged.
    /// </summary>
    public const int RepairAttemptFailed = 2013;

    /// <summary>
    /// An attempt of the automatic repair failed on the local file system (an <see cref="IOException"/> or an
    /// <see cref="UnauthorizedAccessException"/>, e.g. a full disk); the hot store keeps the damaged day, unless the swap lost it
    /// (<see cref="RepairDayMissing"/>). Warning, with the exception. Only the day, the attempt and the time of the next attempt (UTC;
    /// <c>none</c> after the last one) are logged besides it.
    /// </summary>
    public const int RepairFileSystemFailed = 2014;

    /// <summary>
    /// The automatic repair used up its attempts for a damaged day and forgot it: the day stays damaged until the store reports another
    /// damage of it, or the app repairs it; if the last attempt's swap lost the day, a refresh or a restore brings it back. Error. Only the
    /// day and the number of attempts are logged.
    /// </summary>
    public const int RepairGaveUp = 2015;

    /// <summary>
    /// The automatic repair found a day missing from the hot store on a later attempt than its first, and ended: a failed attempt lost the
    /// day (<see cref="WhiteListFlatFileRefresher.RepairAsync"/>), or something else deleted it meanwhile. A refresh or a restore brings it
    /// back. Warning. Only the day and the attempt are logged. A day missing at the first attempt is dropped without an entry.
    /// </summary>
    public const int RepairDayMissing = 2016;
}

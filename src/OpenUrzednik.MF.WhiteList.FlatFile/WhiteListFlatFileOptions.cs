using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// Settings for the MF White List flat file: where the daily archive is downloaded from and prepared, how long the download may take,
/// how many days and archives the caches keep, and the performance profile. Every property is optional; with none set, the defaults below
/// apply.
/// Stores have typed options of their own and are not properties of this class (ADR-0027).
/// </summary>
/// <remarks>Minor versions may add options; each new one is optional and keeps today's behaviour when unset (ADR-0029).</remarks>
public sealed class WhiteListFlatFileOptions
{
    /// <summary>
    /// The directory of the ministry's daily flat files, used when <see cref="DownloadUrl"/> isn't set. The archive of a day is
    /// <c>YYYYMMDD.7z</c> under it.
    /// </summary>
    /// <remarks>
    /// A read-only field, not a constant, so a patch that follows a move of the ministry's host reaches apps that name it without a rebuild.
    /// </remarks>
    // Stryker disable once String : false survivor, Stryker can't activate a static field initializer; an empty URL fails WhiteListFlatFileOptionsTest.DefaultDownloadUrl_Always_IsTheMinistryDirectory (checked by hand)
    public static readonly string DefaultDownloadUrl = "https://wykazpodatnikowvat.mf.gov.pl/plikplaski/";

    /// <summary>
    /// The directory URL the daily archives are downloaded from, e.g. a mirror or a proxy: must be an absolute <c>https</c> URL without a
    /// query or fragment (a trailing <c>/</c> is added when missing). When <see langword="null"/>, <see cref="DefaultDownloadUrl"/> is used.
    /// </summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "The same shape as the released NbpOptions.ApiUrl and WhiteListOptions.ApiUrl: a string binds from configuration as is, and the options validator parses it.")]
    public string? DownloadUrl { get; set; }

    /// <summary>
    /// The directory where a day's archive and working file are prepared (about 0.5 GB of free space per day). When set, it must be a
    /// rooted path (not empty or white space). When <see langword="null"/>, a fixed folder under
    /// <see cref="Environment.SpecialFolder.LocalApplicationData"/> is used.
    /// </summary>
    public string? WorkDirectory { get; set; }

    /// <summary>
    /// Deadline for the whole download of one archive, not for one request. Must be positive (at most <see cref="int.MaxValue"/>
    /// milliseconds) or <see cref="System.Threading.Timeout.InfiniteTimeSpan"/>. When <see langword="null"/>, it is 30 minutes. It does
    /// not fall back to <see cref="HttpClient.Timeout"/>, unlike the options of the API clients. It runs on the client's
    /// <see cref="TimeProvider"/>.
    /// </summary>
    public TimeSpan? Timeout { get; set; }

    /// <summary>
    /// How many times one download may resume after its connection breaks, asking the host for the rest of the archive with HTTP
    /// <c>Range</c> instead of starting again (#457). 0 switches resuming off; a negative number is invalid. Defaults to 3. Each resume
    /// is another request, which may count against the host's download limit, and all of them share <see cref="Timeout"/>.
    /// </summary>
    public int MaxDownloadResumes { get; set; } = WhiteListFlatFileConnection.DefaultMaxDownloadResumes;

    /// <summary>
    /// How many days the hot store (the refresher's <c>store</c>) keeps, the input of the default retention policy
    /// (<see cref="WhiteListFlatFileNewestDaysRetentionPolicy"/>; a policy of the app's own decides on its own). Must be at least 1.
    /// Defaults to 2.
    /// </summary>
    public int MaxStoreDays { get; set; } = 2;

    /// <summary>
    /// How many days the archive store, the cold cache (the refresher's <c>archiveStore</c>), keeps archives of, oldest first out; a
    /// day's previous archive counts with its day. 0 switches the cold cache off; a negative number is invalid. Defaults to 30, the
    /// number of days the ministry keeps its files.
    /// </summary>
    public int MaxArchiveDays { get; set; } = 30;

    /// <summary>
    /// How many days the refresher keeps the ministry's original <c>.7z</c> archives of in its optional ministry archive store (its
    /// <c>ministryArchiveStore</c>), oldest first out (see <see cref="WhiteListFlatFileRefresher"/>); without that store it has no effect. Must be at least 1. Defaults to 30, the
    /// number of days the ministry keeps its files. That store needs a directory of its own, e.g. an <c>originals</c> folder next to the
    /// cold cache's: the refresher rejects two <see cref="WhiteListFlatFileDiskArchiveStore"/>s of one directory.
    /// </summary>
    public int MaxMinistryArchiveDays { get; set; } = 30;

    /// <summary>
    /// What the refresher does when a day's archive in the archive store fails its check:
    /// <see cref="WhiteListFlatFileDamagedArchive.Redownload"/> (the default) downloads the day again and keeps the damaged archive as the
    /// day's previous one, <see cref="WhiteListFlatFileDamagedArchive.KeepPrevious"/> restores the day's previous archive instead.
    /// </summary>
    public WhiteListFlatFileDamagedArchive DamagedArchive { get; set; }

    /// <summary>
    /// The performance profile (ADR-0027): <see cref="WhiteListFlatFileProfile.Balanced"/> (the default),
    /// <see cref="WhiteListFlatFileProfile.Memory"/> or <see cref="WhiteListFlatFileProfile.Speed"/>. It sets the defaults of the
    /// options where speed costs memory or threads, today <see cref="MaxMaskCandidateThreads"/>, <see cref="ValidatorSecondThread"/>,
    /// <see cref="DecodeMethod"/> and the disk store's <see cref="WhiteListFlatFileDiskStoreOptions.ReadMethod"/> (which the store takes
    /// from the dependency injection package that builds it, not from these options); an option set on its own wins over the profile.
    /// </summary>
    public WhiteListFlatFileProfile Profile { get; set; }

    /// <summary>
    /// The most threads the verifier spreads one check's mask candidates over, the chains of a virtual account it computes after the
    /// account's own hash isn't found at a bank with masks. Must be at least 1; 1 computes them on the calling thread. When
    /// <see langword="null"/>, <see cref="Profile"/> decides: <see cref="Environment.ProcessorCount"/> with
    /// <see cref="WhiteListFlatFileProfile.Speed"/>, else 1. More threads cut one check's latency and lower the checks per second when
    /// every core is busy.
    /// </summary>
    public int? MaxMaskCandidateThreads { get; set; }

    /// <summary>
    /// How <see cref="WhiteListFlatFileDownloadClient"/> decodes the ministry's <c>.7z</c> archive in
    /// <see cref="WhiteListFlatFileDownloadClient.DownloadAsync(DateTime, CancellationToken)"/> and
    /// <see cref="WhiteListFlatFileDownloadClient.OpenArchiveAsync(DateTime, Stream, CancellationToken)"/>, so in every refresh. The
    /// client reads it from the options given to its constructor: give it the same options as the verifier.
    /// <see cref="WhiteListFlatFileDecodeMethod.SingleStream"/> decodes on the calling flow, <see cref="WhiteListFlatFileDecodeMethod.Pipelined"/>
    /// with a thread of its own for the decompression and 8 MiB of buffers. When <see langword="null"/>, <see cref="Profile"/> decides: <see cref="WhiteListFlatFileDecodeMethod.Pipelined"/> with
    /// <see cref="WhiteListFlatFileProfile.Speed"/> on a machine with at least three logical processors
    /// (<see cref="Environment.ProcessorCount"/>), else <see cref="WhiteListFlatFileDecodeMethod.SingleStream"/>; a value set here is
    /// used on any machine.
    /// </summary>
    public WhiteListFlatFileDecodeMethod? DecodeMethod { get; set; }

    /// <summary>
    /// Whether the check of a binary day file (every day the download client opens, decodes or refreshes) runs its structural checks,
    /// the order of the lists, their indexes and the masks, on a second thread while the block checksums run on the calling thread.
    /// It cuts the check's time on .NET Framework by about a quarter (83.5 against 109.3 ms for the real day; no measurable gain on .NET 10,
    /// 51.3 against 53.4 ms) and costs a thread-pool thread and a second read buffer (+0.4 MB allocated) while a day is checked; the checks
    /// find the same errors either way. When <see langword="null"/>, <see cref="Profile"/> decides:
    /// <see langword="false"/> with <see cref="WhiteListFlatFileProfile.Memory"/>, else <see langword="true"/>, except on a machine
    /// with fewer than 3 logical processors (<see cref="Environment.ProcessorCount"/>), where the check stays on one thread; a value
    /// set here always wins.
    /// </summary>
    public bool? ValidatorSecondThread { get; set; }

    /// <summary>
    /// Whether <see cref="WhiteListFlatFileDownloadClient"/> decodes a <c>.7z</c> archive that doesn't have the ministry's layout:
    /// <see langword="false"/> (the default) refuses it as a <see cref="Core.Errors.SerializationError"/> before SharpCompress reads it.
    /// The layout is that of the ministry's archive of 14.12.2026: a 7z minor version of at least 3, a file list packed with LZMA (a dictionary
    /// of at most 1 MiB), and data in one folder of one LZMA2 or LZMA coder (a dictionary of at most 64 MiB). With
    /// <see langword="true"/> the checks still run, and an archive they would refuse is decoded anyway and logged as
    /// <see cref="WhiteListFlatFileLogEvents.ArchiveLayoutAccepted"/>; a damaged archive and the other checks (the limits, the entries,
    /// the checksum) still fail it. The client reads it in its constructor, as <see cref="DecodeMethod"/>, so every download, opened
    /// archive and refresh follows it.
    /// </summary>
    /// <remarks>
    /// Security: an archive of another layout reaches much more of SharpCompress (other coders, filters, encryption, header fields),
    /// where a damaged or hostile archive may throw exception types this package doesn't turn into results (it catches the ones its fuzz
    /// tests found), or make SharpCompress's LZMA window grow, as the data unpacks, up to the dictionary its header declares. Set it
    /// only after the ministry has changed its archive, and only until a release of this package reads the new layout.
    /// </remarks>
    public bool AcceptOtherArchiveLayouts { get; set; }

    /// <summary>
    /// Checks the values the package would reject, e.g. to fail at startup instead of on the first refresh.
    /// </summary>
    /// <exception cref="ArgumentException"><see cref="DownloadUrl"/> isn't an absolute <c>https</c> URL without a query or fragment,
    /// <see cref="WorkDirectory"/> is empty or not a rooted path, <see cref="Timeout"/> isn't positive (at most
    /// <see cref="int.MaxValue"/> milliseconds) or <see cref="System.Threading.Timeout.InfiniteTimeSpan"/>,
    /// <see cref="MaxDownloadResumes"/> is negative, <see cref="MaxStoreDays"/> or <see cref="MaxMinistryArchiveDays"/> is less than 1, or <see cref="MaxArchiveDays"/> is
    /// negative, or <see cref="MaxMaskCandidateThreads"/> is set and less than 1.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="DamagedArchive"/> or <see cref="Profile"/> isn't a defined value, or
    /// <see cref="DecodeMethod"/> is set and isn't.</exception>
    public void Validate()
    {
        // Locals and `is not null`, not pattern variables, so that mutation testing checks the calls: see RestOptions (ADR-0028).
        var downloadUrl = DownloadUrl;
        if (downloadUrl is not null)
            RestOptions.ParseBaseUrl(downloadUrl, WhiteListFlatFileConnection.DisplayName, nameof(DownloadUrl));

        var workDirectory = WorkDirectory;
        if (workDirectory is not null && (string.IsNullOrWhiteSpace(workDirectory) || !Path.IsPathRooted(workDirectory)))
            throw new ArgumentException($"Invalid {WhiteListFlatFileConnection.DisplayName} work directory: it must be a rooted path.", nameof(WorkDirectory));

        RestOptions.ValidateTimeout(Timeout, WhiteListFlatFileConnection.DisplayName, nameof(Timeout));

        if (MaxDownloadResumes < 0)
            throw new ArgumentException(
                $"Invalid {WhiteListFlatFileConnection.DisplayName} download resume limit: {MaxDownloadResumes.ToString(CultureInfo.InvariantCulture)}. It must be 0 (no resume) or more.",
                nameof(MaxDownloadResumes));

        if (MaxStoreDays < 1)
            throw new ArgumentException(
                $"Invalid {WhiteListFlatFileConnection.DisplayName} hot store size: {MaxStoreDays.ToString(CultureInfo.InvariantCulture)}. It must be at least 1 day.",
                nameof(MaxStoreDays));

        if (MaxArchiveDays < 0)
            throw new ArgumentException(
                $"Invalid {WhiteListFlatFileConnection.DisplayName} archive store size: {MaxArchiveDays.ToString(CultureInfo.InvariantCulture)}. It must be 0 (cold cache off) or more.",
                nameof(MaxArchiveDays));

        if (MaxMinistryArchiveDays < 1)
            throw new ArgumentException(
                $"Invalid {WhiteListFlatFileConnection.DisplayName} ministry archive store size: {MaxMinistryArchiveDays.ToString(CultureInfo.InvariantCulture)}. It must be at least 1 day.",
                nameof(MaxMinistryArchiveDays));

        if (!Enum.IsDefined(DamagedArchive))
            throw new ArgumentOutOfRangeException(nameof(DamagedArchive), DamagedArchive, $"Invalid {WhiteListFlatFileConnection.DisplayName} damaged-archive handling.");

        if (!Enum.IsDefined(Profile))
            throw new ArgumentOutOfRangeException(nameof(Profile), Profile, $"Invalid {WhiteListFlatFileConnection.DisplayName} performance profile.");

        var decodeMethod = DecodeMethod;
        if (decodeMethod.HasValue && !Enum.IsDefined(decodeMethod.GetValueOrDefault()))
            throw new ArgumentOutOfRangeException(nameof(DecodeMethod), decodeMethod.GetValueOrDefault(), $"Invalid {WhiteListFlatFileConnection.DisplayName} decode method.");

        var maxThreads = MaxMaskCandidateThreads;
        if (maxThreads.HasValue && maxThreads.GetValueOrDefault() < 1)
            throw new ArgumentException(
                $"Invalid {WhiteListFlatFileConnection.DisplayName} mask candidate thread limit: {maxThreads.GetValueOrDefault().ToString(CultureInfo.InvariantCulture)}. It must be at least 1 thread.",
                nameof(MaxMaskCandidateThreads));
    }
}

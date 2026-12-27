namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// Decides which days the hot store drops after a refresh or a restore (ADR-0027), so one hot store serves daily checks and audits of
/// past days. The default is <see cref="WhiteListFlatFileNewestDaysRetentionPolicy"/>, which <see cref="WhiteListFlatFileRefresher"/>
/// creates from <see cref="WhiteListFlatFileOptions.HotCacheMaxDays"/> when it is given no policy; an app with other needs (cap
/// restored days, keep them for a week, keep month ends) supplies its own.
/// </summary>
/// <remarks>
/// <para>
/// A policy is a synchronous function without I/O. The context holds only what the refresher alone knows at the call; a policy that
/// needs a clock or settings takes them in its constructor (a <see cref="TimeProvider"/>, typed options of its own). One that throws is
/// an app bug: the exception propagates from the refresh or restore, after the import.
/// </para>
/// <para>
/// This contract is frozen once released (ADR-0029): a new capability comes as a new interface that the library checks with
/// <c>is</c>.
/// </para>
/// </remarks>
public interface IWhiteListFlatFileRetentionPolicy
{
    /// <summary>
    /// Selects the stored days to delete. The refresher deletes, once each, only the returned days that are in
    /// <see cref="WhiteListFlatFileRetentionContext.StoredDays"/> and aren't <see cref="WhiteListFlatFileRetentionContext.AddedDay"/>
    /// (by date); anything else in the result is ignored.
    /// </summary>
    /// <param name="context">What the hot store holds after the import, the day just imported and why.</param>
    /// <returns>The days to delete (empty to keep every day); never <see langword="null"/>, which the refresher rejects with an
    /// <see cref="InvalidOperationException"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    IReadOnlyList<DateTime> SelectDaysToDelete(WhiteListFlatFileRetentionContext context);
}

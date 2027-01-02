using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// A hot store that can replace a stored day in one swap (ADR-0027, #554), as <see cref="IWhiteListFlatFileRefresher.RepairAsync"/> needs
/// for a damaged day: <see cref="IWhiteListFlatFileStore.ImportAsync"/> keeps a day the store has. Check for it with <c>is</c>; both
/// built-in stores implement it. For a store without it, the repair deletes the day and imports it, so the day is missing in between.
/// </summary>
/// <remarks>This contract is frozen once released (ADR-0029).</remarks>
public interface IWhiteListFlatFileReplaceableStore
{
    /// <summary>
    /// Replaces a stored day with a newly verified one. Until the swap the store answers from the stored day, and a lookup already running
    /// on it finishes on it; afterwards every lookup answers from the new one. When the replace is cancelled, the stored day stays; it
    /// stays too when the replace fails, unless the store documents a failure that loses it.
    /// </summary>
    /// <param name="day">The day; the caller still disposes it.</param>
    /// <param name="cancellationToken">Cancels the replace; the store then keeps the stored day.</param>
    /// <returns>Success; a <see cref="NotFoundError"/> when the store doesn't have the day (it then stores nothing: use
    /// <see cref="IWhiteListFlatFileStore.ImportAsync"/>); or the store's error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="day"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult> ReplaceAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken = default);
}

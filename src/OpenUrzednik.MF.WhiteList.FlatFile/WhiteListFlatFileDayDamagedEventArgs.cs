using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The damaged day of <see cref="IWhiteListFlatFileDamageSource.DayDamaged"/> and the error that says what is damaged (ADR-0027, #554).
/// </summary>
public sealed class WhiteListFlatFileDayDamagedEventArgs : EventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileDayDamagedEventArgs"/> class.
    /// </summary>
    /// <param name="day">The damaged day; only the date part is used.</param>
    /// <param name="error">The error of the check that found the damage.</param>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is <see langword="null"/>.</exception>
    public WhiteListFlatFileDayDamagedEventArgs(DateTime day, OpenUrzednikError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        Day = DateOnly.FromDateTime(day).ToPublicDate();
        Error = error;
    }

    /// <summary>Gets the damaged day (midnight, <see cref="DateTimeKind.Unspecified"/>).</summary>
    public DateTime Day { get; }

    /// <summary>
    /// Gets the error of the check that found the damage, the one the lookup returns too. From <see cref="WhiteListFlatFileDiskStore"/>
    /// it is an <see cref="IntegrityCheckFailedError"/>: a <see cref="WhiteListFlatFileBlockDamagedError"/> with the block's offset, a
    /// <see cref="WhiteListFlatFileHeaderInvalidError"/> of a prefix index, or the error of a day file that couldn't be opened.
    /// </summary>
    public OpenUrzednikError Error { get; }
}

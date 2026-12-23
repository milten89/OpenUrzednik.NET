using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Checks;

/// <summary>
/// Checks the info a hot store gives back before the verifier hashes with it (ADR-0027): any store, a third-party one too, could give
/// another day, a number of rounds no file has, or a mask the candidates can't be built from.
/// </summary>
internal static class DayInfoCheck
{
    /// <summary>
    /// The first problem of <paramref name="info"/> for a check of <paramref name="day"/>, or <see langword="null"/> when it fits.
    /// </summary>
    /// <returns>A <see cref="WhiteListFlatFileDateMismatchError"/> for another day, a <see cref="WhiteListFlatFileHeaderInvalidError"/>
    /// (<c>transformationCount</c>, <c>maskCount</c> or <c>masks</c>) for a value out of the file's limits.</returns>
    internal static OpenUrzednikError? Check(WhiteListFlatFileDayInfo info, DateOnly day)
    {
        var infoDay = DateOnly.FromDateTime(info.Date);
        if (infoDay.DayNumber != day.DayNumber)
            return new WhiteListFlatFileDateMismatchError("The hot store gave the info of another day than the one requested.", day.ToPublicDate(), infoDay.ToPublicDate());

        var rounds = info.TransformationCount;
        if (rounds < FlatFileLimits.MinTransformationCount || rounds > FlatFileLimits.MaxTransformationCount)
            return new WhiteListFlatFileHeaderInvalidError("The hot store gave a number of rounds out of the flat file's limits.", "transformationCount");

        var masks = info.Masks;
        if (masks.Count > FlatFileLimits.MaxMaskCount)
            return new WhiteListFlatFileHeaderInvalidError("The hot store gave more masks than the flat file's limit.", "maskCount");

        for (var i = 0; i < masks.Count; i++)
        {
            // A null mask is invalid too: an empty span has the wrong length.
            if (!DayMasks.IsValid(masks[i].AsSpan()))
                return new WhiteListFlatFileHeaderInvalidError("The hot store gave an invalid mask.", "masks");
        }

        return null;
    }
}

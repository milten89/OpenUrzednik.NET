using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// One verified, decoded day of the flat file (ADR-0027): its date, number of rounds and masks, and both sorted lists of hashes in
/// the library's working file, read through <see cref="OpenActive"/> and <see cref="OpenExempt"/>. Only the library creates it, after
/// checking the file. Disposing the day deletes the working file.
/// </summary>
/// <remarks>
/// A store's import gets the day and copies what it needs through the readers; the hashes come in the file's sorted order. The day
/// holds no NIP, account or hex text, and its masks aren't personal data.
/// </remarks>
public sealed class WhiteListFlatFileDay : IDisposable
{
    private readonly string _path;
    private readonly BinaryDayLayout _layout;
    private bool _disposed;

    internal WhiteListFlatFileDay(string path, BinaryDayInfo info)
    {
        _path = path;
        _layout = info.Layout;
        Date = info.Date.ToPublicDate();
        TransformationCount = info.TransformationCount;
        Masks = info.Masks;
        ActiveCount = info.ActiveCount;
        ExemptCount = info.ExemptCount;
    }

    /// <summary>Gets the day of the file (midnight, <see cref="DateTimeKind.Unspecified"/>), the date every hash of it includes.</summary>
    public DateTime Date { get; }

    /// <summary>Gets the number of SHA-512 rounds of each hash chain (<c>liczbaTransformacji</c>), 5,000 in the files so far.</summary>
    public int TransformationCount { get; }

    /// <summary>
    /// Gets the masks of virtual accounts (<c>maski</c>): 26 characters each, digits (the bank's number), <c>X</c> and <c>Y</c>.
    /// They aren't personal data.
    /// </summary>
    public IReadOnlyList<string> Masks { get; }

    /// <summary>Gets the number of hashes of active VAT taxpayers (<c>skrotyPodatnikowCzynnych</c>).</summary>
    public long ActiveCount { get; }

    /// <summary>Gets the number of hashes of VAT taxpayers exempt from VAT (<c>skrotyPodatnikowZwolnionych</c>).</summary>
    public long ExemptCount { get; }

    /// <summary>
    /// Opens a reader of the hashes of active taxpayers, in their sorted order, from <paramref name="startIndex"/>. The file is opened
    /// on the first read.
    /// </summary>
    /// <param name="startIndex">The position of the first hash to read, from 0 to <see cref="ActiveCount"/> (the end).</param>
    /// <returns>A new, independent reader; dispose it after use.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="startIndex"/> is negative or greater than <see cref="ActiveCount"/>.</exception>
    /// <exception cref="ObjectDisposedException">The day was disposed.</exception>
    public WhiteListFlatFileHashReader OpenActive(long startIndex = 0) => Open(BinaryDayFormat.ActiveListOffset, ActiveCount, startIndex);

    /// <summary>
    /// Opens a reader of the hashes of exempt taxpayers, in their sorted order, from <paramref name="startIndex"/>. The file is opened
    /// on the first read.
    /// </summary>
    /// <param name="startIndex">The position of the first hash to read, from 0 to <see cref="ExemptCount"/> (the end).</param>
    /// <returns>A new, independent reader; dispose it after use.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="startIndex"/> is negative or greater than <see cref="ExemptCount"/>.</exception>
    /// <exception cref="ObjectDisposedException">The day was disposed.</exception>
    public WhiteListFlatFileHashReader OpenExempt(long startIndex = 0) => Open(_layout.ExemptListOffset, ExemptCount, startIndex);

    /// <summary>
    /// Deletes the working file. A reader still open keeps reading what it has; a file the operating system won't delete yet stays in the
    /// work directory, which the library cleans later. Calling it again does nothing.
    /// </summary>
    public void Dispose()
    {
        _disposed = true;

        // Dispose doesn't throw (CA1065): a file in use or a lost permission leaves the file for a later clean-up of the work directory.
        try
        {
            File.Delete(_path);
        }
        catch (IOException)
        {
            // Left for a later clean-up of the work directory (see above).
        }
        catch (UnauthorizedAccessException)
        {
            // Left for a later clean-up of the work directory (see above).
        }
    }

    private WhiteListFlatFileHashReader Open(long listOffset, long count, long startIndex)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(WhiteListFlatFileDay));
        if (startIndex < 0 || startIndex > count)
            throw new ArgumentOutOfRangeException(nameof(startIndex), startIndex, "The start index must be between 0 and the list's count.");

        return new WhiteListFlatFileHashReader(_path, listOffset, count, startIndex);
    }
}

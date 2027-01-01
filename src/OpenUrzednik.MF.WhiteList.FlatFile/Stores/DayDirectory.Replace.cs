using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

// The replacement of a stored day by a newly verified one (#554): the swap, and what undoes one that fails. A file of its own so that its
// mutants get a mutation shard of their own (ADR-0028's split by file); the class's description is in DayDirectory.cs.
internal sealed partial class DayDirectory
{
    /// <summary>
    /// Replaces the stored day with <paramref name="day"/>, written and flushed under a hidden name first, as an import does. A lookup that
    /// holds the old file finishes on it, and the swap forgets the damage recorded for the day.
    /// </summary>
    internal async Task<OpenUrzednikResult> ReplaceAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        await _writes.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return Replace(day);
        }
        finally
        {
            _writes.Release();
        }
    }

    // Under the lock of the writes.
    private OpenUrzednikResult Replace(WhiteListFlatFileDay day)
    {
        day.ThrowIfDisposed();
        var damagedBlocks = day.DamagedBlocks;
        if (damagedBlocks.Length != 0)
        {
            return new WhiteListFlatFileBlockDamagedError(
                "A block of the day's file doesn't match its checksum, and only a whole day replaces a stored one.", BlockTable.Offset(damagedBlocks[0]));
        }

        var date = DateOnly.FromDateTime(day.Date);
        var target = DayPath(date);
        if (!File.Exists(target))
        {
            RetireLease(date.DayNumber);
            return NotFoundError(date);
        }

        var temporary = HiddenPath(ImportPrefix);
        var tombstone = HiddenPath(TombstonePrefix);
        var original = day.CurrentPath;
        bool swapped;
        try
        {
            MoveOrCopy(day, original, temporary);
            swapped = Swap(temporary, target, tombstone);
        }
        catch (IOException)
        {
            UndoImport(day, temporary, original);
            throw;
        }
        catch (UnauthorizedAccessException)
        {
            UndoImport(day, temporary, original);
            throw;
        }

        if (!swapped)
            UndoImport(day, temporary, original);
        else if (Moved(day, temporary))
            day.Release(target);

        // The lease maps the old file: it goes before the old file's delete, so that even an older Windows deletes the file at once. After
        // a swap in one rename there is no such file, and the delete does nothing.
        RetireLease(date.DayNumber);
        TryDelete(tombstone);
        return OpenUrzednikResult.Success();
    }

    // Puts the import's file in the stored day's place, in one rename where the system allows it: on Linux and macOS, also while the old
    // file is mapped. Windows refuses to rename over a file that this or another process holds open or mapped, but it lets the file itself
    // be renamed (the lookups share its delete), so there the old file goes aside first: the day is missing for the moment between the two
    // renames, which the maintainer accepted (#554, D5). False when another process stored the day in that moment: its file stays.
    private bool Swap(string temporary, string target, string tombstone)
    {
        try
        {
            MoveFile(temporary, target, true);
            return true;
        }
        catch (IOException)
        {
            // The old file goes aside first, below; a failure that isn't the refusal above comes back there.
        }
        catch (UnauthorizedAccessException)
        {
            // As above: .NET's File.Move reports Windows' refusal so.
        }

        return SwapAside(temporary, target, tombstone);
    }

    private bool SwapAside(string temporary, string target, string tombstone)
    {
        try
        {
            Rename(target, tombstone);
        }
        catch (IOException exception) when (IsNotFound(exception))
        {
            // Gone meanwhile: another process deleted the day, which the one rename above wouldn't have noticed either.
        }

        try
        {
            Rename(temporary, target);
            return true;
        }
        catch (IOException) when (File.Exists(target))
        {
            return false;
        }
        catch (IOException)
        {
            TryPutBack(tombstone, target);
            throw;
        }
        catch (UnauthorizedAccessException)
        {
            TryPutBack(tombstone, target);
            throw;
        }
    }

    // The old day's file goes back to its name after the swap failed.
    private void TryPutBack(string tombstone, string target)
    {
        try
        {
            Rename(tombstone, target);
        }
        catch (IOException)
        {
            // The day stays missing, and the swap's own failure propagates: a refresh or a restore brings the day back.
        }
        catch (UnauthorizedAccessException)
        {
            // As above.
        }
    }
}

namespace OpenUrzednik.Benchmarks.Infrastructure;

/// <summary>
/// Joins paths by concatenation, as the package does (CodeQL cs/path-combine): <c>Path.Join</c> isn't on .NET Framework, and
/// <c>Path.Combine</c> drops the directory when the name is rooted.
/// </summary>
internal static class PathUtil
{
    internal static string Join(string directory, string name)
    {
        if (directory.Length == 0)
            return name;

        var last = directory[directory.Length - 1];
        return last == Path.DirectorySeparatorChar || last == Path.AltDirectorySeparatorChar
            ? directory + name
            : directory + Path.DirectorySeparatorChar + name;
    }

    internal static string Join(string directory, string name, string name2) => Join(Join(directory, name), name2);

    /// <summary>The repository root (the folder with <c>OpenUrzednik.slnx</c>) above <paramref name="start"/>, or null.</summary>
    internal static string? FindRepositoryRoot(string start)
    {
        for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Join(directory.FullName, "OpenUrzednik.slnx")))
                return directory.FullName;
        }

        return null;
    }

    /// <summary>Deletes a file if it exists (an empty path is none); a file another process holds is left in place.</summary>
    internal static void DeleteQuietly(string path)
    {
        if (path.Length == 0)
            return;

        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Left in place: another process holds it.
        }
        catch (UnauthorizedAccessException)
        {
            // Left in place: no permission.
        }
    }

    /// <summary>Deletes every file in a directory (not recursive), quietly.</summary>
    internal static void EmptyDirectory(string directory)
    {
        if (!Directory.Exists(directory))
            return;

        foreach (var file in Directory.GetFiles(directory))
            DeleteQuietly(file);
    }
}

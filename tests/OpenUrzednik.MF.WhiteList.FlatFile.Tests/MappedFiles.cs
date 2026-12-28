using System.Runtime.InteropServices;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// Whether this process still holds a file open or mapped, checked the same way on Windows and Linux: an exclusive open fails while any
/// handle of the file is open (Windows' share modes, .NET's <c>flock</c> on Unix), Windows refuses to truncate a file a view maps, and
/// Linux lists every mapping in <c>/proc/self/maps</c>.
/// </summary>
internal static class MappedFiles
{
    /// <summary>
    /// Whether the operating system refuses another writer for a file this process holds open without write sharing (Windows): a test
    /// that changes or truncates such a file runs on Linux only, where file locks are advisory.
    /// </summary>
    internal static bool RefusesWriters => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    /// <summary>The file is open in this process: an exclusive open fails.</summary>
    internal static void ShouldBeHeld(string path)
        => Should.Throw<IOException>(() => new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose());

    /// <summary>No handle and no mapping of the file is left: it opens exclusively and can be truncated and written back.</summary>
    internal static void ShouldBeReleased(string path)
    {
        var bytes = File.ReadAllBytes(path);
        using (var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            file.SetLength(0);
            file.Write(bytes, 0, bytes.Length);
        }

        if (File.Exists("/proc/self/maps"))
            File.ReadAllText("/proc/self/maps").ShouldNotContain(Path.GetFullPath(path));
    }
}

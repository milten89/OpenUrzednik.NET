namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>A new, empty directory under the temp folder, deleted with everything in it on dispose.</summary>
internal sealed class TempDirectory : IDisposable
{
    // GetTempPath ends with a separator; concatenation, not Path.Combine (CodeQL cs/path-combine).
    public TempDirectory()
    {
        FullPath = Path.GetTempPath() + "oun-flat-file-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(FullPath);
    }

    public string FullPath { get; }

    public string File(string name) => FullPath + Path.DirectorySeparatorChar + name;

    public string[] Files() => Directory.GetFiles(FullPath);

    public void Dispose()
    {
        try
        {
            Directory.Delete(FullPath, recursive: true);
        }
        catch (IOException)
        {
            // A file a test left open on Windows; the temp folder's own clean-up removes it.
        }
    }
}

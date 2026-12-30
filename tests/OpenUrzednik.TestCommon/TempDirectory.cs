namespace OpenUrzednik.TestCommon;

/// <summary>A new, empty directory under the temp folder, deleted with everything in it on dispose. Shared by the flat-file package's
/// tests and its dependency injection package's.</summary>
public sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        FullPath = Path.Join(Path.GetTempPath(), "oun-flat-file-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(FullPath);
    }

    public string FullPath { get; }

    public string File(string name) => Path.Join(FullPath, name);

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

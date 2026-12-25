namespace OpenUrzednik.Core.Tests.Polyfills;

// TestCommon's asynchronous File methods for .NET Framework (tests/OpenUrzednik.TestCommon/Polyfills/AsyncPolyfills.cs); on .NET the
// tests run the BCL's. Each test works in a directory of its own under the temp folder.
public sealed partial class FilePolyfillsTest : IDisposable
{
    private readonly string _directory = Path.Join(Path.GetTempPath(), "oun-file-polyfills-" + Guid.NewGuid().ToString("N"));

    public FilePolyfillsTest() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // A file a test left open on Windows; the temp folder's own clean-up removes it.
        }
    }

    private string GetTestFilePath() => Path.Join(_directory, Guid.NewGuid().ToString("N"));

    // The arrange and assert steps use the synchronous File methods, not the members under test.
    private static void CreateEmptyFile(string path) => File.Create(path).Dispose();

    private static void WriteBytes(string path, byte[] bytes) => File.WriteAllBytes(path, bytes);

    private static byte[] ReadBytes(string path) => File.ReadAllBytes(path);

    private static string ReadText(string path) => File.ReadAllText(path);

    private static void WriteText(string path, string text) => File.WriteAllText(path, text);
}

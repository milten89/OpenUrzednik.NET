#if !NET
namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// <c>File.Move(string, string, bool overwrite)</c> came in .NET Core 3.0: this member gives netstandard2.0 the same signature, so the
/// disk store's call site needs no <c>#if</c>. An existing destination is replaced with <see cref="File.Replace(string, string, string)"/>
/// (both files are in the store's directory, on one volume). It runs once per import.
/// </summary>
internal static class FilePolyfills
{
    extension(File)
    {
        internal static void Move(string sourceFileName, string destFileName, bool overwrite)
        {
            if (overwrite && File.Exists(destFileName))
                File.Replace(sourceFileName, destFileName, null);
            else
                File.Move(sourceFileName, destFileName);
        }
    }
}
#endif

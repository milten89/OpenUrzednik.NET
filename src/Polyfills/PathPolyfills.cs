#if !NET
#if OPEN_URZEDNIK_LINKED_POLYFILL
// Linked into TestCommon (public, for every test project) and the benchmarks, whose code is in OpenUrzednik.* namespaces: C# looks
// up extensions from the innermost namespace outwards, so this copy wins over the src copy a test sees through InternalsVisibleTo
// (System.IO, reached through the implicit using) instead of clashing with it (CS0121).
namespace OpenUrzednik;
#else
namespace System.IO;
#endif

/// <summary>
/// <c>Path.Join</c>, which .NET Framework and netstandard2.0 lack: it joins the parts with a separator and, unlike
/// <c>Path.Combine</c> (banned in the repository), keeps the earlier parts when a later one is rooted.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "C# 14 compiles each extension block into a nested marker type of this class; CA1034 reports that generated type, not a nested type the code declares.")]
#if OPEN_URZEDNIK_LINKED_POLYFILL
public
#else
internal
#endif
static class PathPolyfills
{
    extension(Path)
    {
        public static string Join(string? path1, string? path2) => JoinCore([path1, path2]);

        public static string Join(string? path1, string? path2, string? path3) => JoinCore([path1, path2, path3]);

        public static string Join(string? path1, string? path2, string? path3, string? path4) => JoinCore([path1, path2, path3, path4]);

        public static string Join(params string?[] paths) => JoinCore(paths ?? throw new ArgumentNullException(nameof(paths)));
    }

    // As .NET's Path.Join: empty parts are skipped, and a separator goes between two parts unless one of them already has it there.
    private static string JoinCore(string?[] paths)
    {
        var builder = new System.Text.StringBuilder();
        foreach (var path in paths)
        {
            if (string.IsNullOrEmpty(path))
                continue;
            if (builder.Length > 0 && !IsSeparator(builder[builder.Length - 1]) && !IsSeparator(path![0]))
                builder.Append(Path.DirectorySeparatorChar);
            builder.Append(path);
        }

        return builder.ToString();
    }

    private static bool IsSeparator(char character) => character == Path.DirectorySeparatorChar || character == Path.AltDirectorySeparatorChar;
}
#endif

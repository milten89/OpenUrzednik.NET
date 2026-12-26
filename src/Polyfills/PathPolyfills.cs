// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Ported from dotnet/runtime at ba7e71b3cf9c1489c4fe0d96563e12be3312be7e (src/libraries/System.Private.CoreLib/src/System/IO/Path.cs:
// the string overloads of Path.Join and JoinInternal), with string.Concat and StringBuilder in place of the span APIs netstandard2.0
// lacks. tests/OpenUrzednik.Core.Tests/Polyfills/PathPolyfillsTest.Join.cs runs .NET's own Path.Join test data on it.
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
        public static string Join(string? path1, string? path2)
        {
            if (string.IsNullOrEmpty(path1))
                return path2 ?? string.Empty;

            if (string.IsNullOrEmpty(path2))
                return path1!;

            return JoinInternal(path1!, path2!);
        }

        public static string Join(string? path1, string? path2, string? path3)
        {
            if (string.IsNullOrEmpty(path1))
                return Path.Join(path2, path3);

            if (string.IsNullOrEmpty(path2))
                return Path.Join(path1, path3);

            if (string.IsNullOrEmpty(path3))
                return Path.Join(path1, path2);

            return JoinInternal(path1!, path2!, path3!);
        }

        public static string Join(string? path1, string? path2, string? path3, string? path4)
        {
            if (string.IsNullOrEmpty(path1))
                return Path.Join(path2, path3, path4);

            if (string.IsNullOrEmpty(path2))
                return Path.Join(path1, path3, path4);

            if (string.IsNullOrEmpty(path3))
                return Path.Join(path1, path2, path4);

            if (string.IsNullOrEmpty(path4))
                return Path.Join(path1, path2, path3);

            return JoinInternal(path1!, path2!, path3!, path4!);
        }

        public static string Join(params string?[] paths)
        {
            if (paths is null)
                throw new ArgumentNullException(nameof(paths));

            if (paths.Length == 0)
                return string.Empty;

            var maxSize = paths.Length - 1;
            foreach (var path in paths)
                maxSize += path?.Length ?? 0;

            var builder = new System.Text.StringBuilder(maxSize);
            foreach (var path in paths)
            {
                if (string.IsNullOrEmpty(path))
                    continue;

                if (builder.Length == 0)
                {
                    builder.Append(path);
                }
                else
                {
                    if (!IsDirectorySeparator(builder[builder.Length - 1]) && !IsDirectorySeparator(path![0]))
                        builder.Append(Path.DirectorySeparatorChar);

                    builder.Append(path);
                }
            }

            return builder.ToString();
        }
    }

    // The parts are non-empty: the overloads above dealt with empty ones.
    private static string JoinInternal(string first, string second)
        => HasSeparator(first, second) ? string.Concat(first, second) : string.Concat(first, Separator, second);

    private static string JoinInternal(string first, string second, string third)
        => (HasSeparator(first, second), HasSeparator(second, third)) switch
        {
            (false, false) => string.Concat(first, Separator, second, Separator, third),
            (false, true) => string.Concat(first, Separator, second, third),
            (true, false) => string.Concat(first, second, Separator, third),
            (true, true) => string.Concat(first, second, third),
        };

    private static string JoinInternal(string first, string second, string third, string fourth)
        => string.Concat(
            HasSeparator(first, second) ? first : first + Separator,
            HasSeparator(second, third) ? second : second + Separator,
            HasSeparator(third, fourth) ? third : third + Separator,
            fourth);

    private static readonly string Separator = Path.DirectorySeparatorChar.ToString();

    private static bool HasSeparator(string left, string right) => IsDirectorySeparator(left[left.Length - 1]) || IsDirectorySeparator(right[0]);

    // PathInternal.IsDirectorySeparator: on Windows both '\\' and '/', on Unix '/' (DirectorySeparatorChar and AltDirectorySeparatorChar
    // are both '/' there).
    private static bool IsDirectorySeparator(char character) => character == Path.DirectorySeparatorChar || character == Path.AltDirectorySeparatorChar;
}
#endif

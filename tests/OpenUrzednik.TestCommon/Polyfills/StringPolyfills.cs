#if !NET
using System.Text;

namespace System;

/// <summary>The <see cref="StringComparison"/> overloads of <see cref="string"/> that .NET has and .NET Framework doesn't; the tests name the comparison on every target (CA1307).</summary>
[Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "C# 14 compiles each extension block into a nested marker type of this class; CA1034 reports that generated type, not a nested type the code declares.")]
public static class StringPolyfills
{
    public static bool Contains(this string value, string text, StringComparison comparisonType)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.IndexOf(text, comparisonType) >= 0;
    }

    public static bool Contains(this string value, char character, StringComparison comparisonType)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.IndexOf(character.ToString(), comparisonType) >= 0;
    }

    public static bool StartsWith(this string value, char character)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Length > 0 && value[0] == character;
    }

    public static bool EndsWith(this string value, char character)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Length > 0 && value[value.Length - 1] == character;
    }

    public static string Replace(this string value, string oldValue, string? newValue, StringComparison comparisonType)
    {
        ArgumentNullException.ThrowIfNull(value);
        // As .NET's overload: null throws ArgumentNullException, and an empty oldValue (which would match at every position and
        // never advance) ArgumentException.
        ArgumentException.ThrowIfNullOrEmpty(oldValue);
        // An ordinal match is as long as oldValue. A culture-sensitive one can be longer or shorter (ignorable characters,
        // expansions), and .NET Framework has no IndexOf that reports the matched length; the tests replace ordinally only.
        if (comparisonType is not (StringComparison.Ordinal or StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("The test polyfill of string.Replace supports only the ordinal comparisons.");
        var builder = new StringBuilder();
        var position = 0;
        int found;
        while ((found = value.IndexOf(oldValue, position, comparisonType)) >= 0)
        {
            builder.Append(value, position, found - position).Append(newValue);
            position = found + oldValue.Length;
        }

        return builder.Append(value, position, value.Length - position).ToString();
    }

    extension(string)
    {
        public static string Concat(ReadOnlySpan<char> first, ReadOnlySpan<char> second) => string.Concat(first.ToString(), second.ToString());
    }
}
#endif

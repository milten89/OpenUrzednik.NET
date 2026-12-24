#if !NET
using System.Text;

namespace System;

/// <summary>The <see cref="StringComparison"/> overloads of <see cref="string"/> that .NET has and .NET Framework doesn't; the tests name the comparison on every target (CA1307).</summary>
public static class StringPolyfills
{
    public static bool Contains(this string value, string text, StringComparison comparisonType)
        => value.IndexOf(text, comparisonType) >= 0;

    public static bool Contains(this string value, char character, StringComparison comparisonType)
        => value.IndexOf(character.ToString(), comparisonType) >= 0;

    public static bool StartsWith(this string value, char character) => value.Length > 0 && value[0] == character;

    public static bool EndsWith(this string value, char character) => value.Length > 0 && value[value.Length - 1] == character;

    public static string Replace(this string value, string oldValue, string? newValue, StringComparison comparisonType)
    {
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

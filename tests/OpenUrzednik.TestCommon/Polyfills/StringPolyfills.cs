// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/String.Searching.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/String.Comparison.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/String.Manipulation.cs
// Ported from dotnet/runtime (src/libraries/System.Private.CoreLib/src/System/
// String.Searching.cs, String.Comparison.cs and String.Manipulation.cs), for .NET Framework: Contains(string, StringComparison),
// Contains(char, StringComparison) over IndexOf(char, StringComparison) with CompareInfo's char overloads, StartsWith(char),
// EndsWith(char), Replace(string, string?, StringComparison) and Concat(ReadOnlySpan<char>, ReadOnlySpan<char>). Limited:
// Replace with a culture-sensitive comparison needs the length of each match, which a culture match can change (ignorable
// characters, expansions); .NET gets it from CompareInfo.IndexOf(…, out int matchLength), which .NET Framework lacks, so those
// comparisons throw NotSupportedException here (the ordinal ones are .NET's code). The instance is checked for null (CA1062), where
// .NET's instance methods throw NullReferenceException. tests/OpenUrzednik.Core.Tests/Polyfills runs .NET's tests of these members
// on them (net472) and on the BCL (.NET).
#if !NET
using System.Globalization;
using System.Text;

namespace System;

/// <summary>The <see cref="StringComparison"/> overloads of <see cref="string"/> that .NET has and .NET Framework doesn't; the tests name the comparison on every target (CA1307).</summary>
[Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "C# 14 compiles each extension block into a nested marker type of this class; CA1034 reports that generated type, not a nested type the code declares.")]
public static class StringPolyfills
{
    public static bool Contains(this string text, string value, StringComparison comparisonType)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.IndexOf(value, comparisonType) >= 0;
    }

    public static bool Contains(this string text, char value, StringComparison comparisonType)
    {
        ArgumentNullException.ThrowIfNull(text);
        return IndexOf(text, value, comparisonType) >= 0;
    }

    public static bool StartsWith(this string text, char value)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length != 0 && text[0] == value;
    }

    public static bool EndsWith(this string text, char value)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lastPos = text.Length - 1;
        return ((uint)lastPos < (uint)text.Length) && text[lastPos] == value;
    }

    public static string Replace(this string text, string oldValue, string? newValue, StringComparison comparisonType)
    {
        ArgumentNullException.ThrowIfNull(text);
        switch (comparisonType)
        {
            case StringComparison.CurrentCulture:
            case StringComparison.CurrentCultureIgnoreCase:
            case StringComparison.InvariantCulture:
            case StringComparison.InvariantCultureIgnoreCase:
                ArgumentException.ThrowIfNullOrEmpty(oldValue);
                throw new NotSupportedException("The test polyfill of string.Replace supports only the ordinal comparisons: .NET Framework can't report the length of a culture-sensitive match.");

            case StringComparison.Ordinal:
                return text.Replace(oldValue, newValue);

            case StringComparison.OrdinalIgnoreCase:
                return ReplaceCore(text, oldValue, newValue, CultureInfo.InvariantCulture.CompareInfo, CompareOptions.OrdinalIgnoreCase);

            default:
                throw new ArgumentException("The string comparison type passed in is currently not supported.", nameof(comparisonType));
        }
    }

    extension(string)
    {
        public static string Concat(ReadOnlySpan<char> str0, ReadOnlySpan<char> str1)
        {
            var length = checked(str0.Length + str1.Length);
            if (length == 0)
                return string.Empty;

            var result = new char[length];
            str0.CopyTo(result);
            str1.CopyTo(result.AsSpan(str0.Length));
            return new string(result);
        }
    }

    private static int IndexOf(string text, char value, StringComparison comparisonType)
        => comparisonType switch
        {
            StringComparison.CurrentCulture or StringComparison.CurrentCultureIgnoreCase => CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, value, GetCaseCompareOfComparisonCulture(comparisonType)),
            StringComparison.InvariantCulture or StringComparison.InvariantCultureIgnoreCase => CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, value, GetCaseCompareOfComparisonCulture(comparisonType)),
            StringComparison.Ordinal => text.IndexOf(value),
            StringComparison.OrdinalIgnoreCase => CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, value, CompareOptions.OrdinalIgnoreCase),
            _ => throw new ArgumentException("The string comparison type passed in is currently not supported.", nameof(comparisonType)),
        };

    private static CompareOptions GetCaseCompareOfComparisonCulture(StringComparison comparisonType)
        => (CompareOptions)((int)comparisonType & (int)CompareOptions.IgnoreCase);

    // .NET's ReplaceCore for an ordinal-ignore-case search, where every match is as long as oldValue. It returns the instance itself
    // when nothing matches, as .NET's does.
    private static string ReplaceCore(string text, string oldValue, string? newValue, CompareInfo compareInfo, CompareOptions options)
    {
        ArgumentException.ThrowIfNullOrEmpty(oldValue);

        StringBuilder? result = null;
        var start = 0;
        int index;
        while ((index = compareInfo.IndexOf(text, oldValue, start, options)) >= 0)
        {
            result ??= new StringBuilder(text.Length);
            result.Append(text, start, index - start).Append(newValue);
            start = index + oldValue.Length;
        }

        return result is null ? text : result.Append(text, start, text.Length - start).ToString();
    }
}
#endif

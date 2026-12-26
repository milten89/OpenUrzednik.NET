// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/String.Comparison.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/String.Searching.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/String.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/Enum.cs
// Ported from dotnet/runtime: string.EndsWith(char) (src/libraries/System.Private.CoreLib/
// src/System/String.Comparison.cs, without the JIT-only IsKnownConstant fast path), string.IndexOf(char, StringComparison)
// (String.Searching.cs, with CompareInfo's char overloads that netstandard2.0 has; .NET's OrdinalIgnoreCase search is CompareInfo's
// OrdinalIgnoreCase here, the one netstandard2.0 has), string.Create(IFormatProvider, …) (String.cs: the interpolation becomes a
// FormattableString, formatted with the provider as DefaultInterpolatedStringHandler formats it) and Enum.IsDefined<TEnum>
// (Enum.cs reads the enum's metadata directly; netstandard2.0 has only the Type overload, which answers the same question).
// netstandard2.0 only (src/Directory.Build.props): BCL members .NET has, with the .NET names, so call sites need no #if.
// tests/OpenUrzednik.Http.Tests/Polyfills runs .NET's own tests of these members on them (net472) and on the BCL (.NET).

using System.Globalization;

namespace System;

internal static class StringPolyfill
{
    internal static bool EndsWith(this string value, char c)
    {
        var lastPos = value.Length - 1;
        return ((uint)lastPos < (uint)value.Length) && value[lastPos] == c;
    }

    internal static int IndexOf(this string value, char c, StringComparison comparisonType)
        => comparisonType switch
        {
            StringComparison.CurrentCulture or StringComparison.CurrentCultureIgnoreCase => CultureInfo.CurrentCulture.CompareInfo.IndexOf(value, c, GetCaseCompareOfComparisonCulture(comparisonType)),
            StringComparison.InvariantCulture or StringComparison.InvariantCultureIgnoreCase => CultureInfo.InvariantCulture.CompareInfo.IndexOf(value, c, GetCaseCompareOfComparisonCulture(comparisonType)),
            StringComparison.Ordinal => value.IndexOf(c),
            StringComparison.OrdinalIgnoreCase => CultureInfo.InvariantCulture.CompareInfo.IndexOf(value, c, CompareOptions.OrdinalIgnoreCase),
            _ => throw new ArgumentException("The string comparison type passed in is currently not supported.", nameof(comparisonType)),
        };

    // The culture values of StringComparison are 0 to 3, with IgnoreCase in the lowest bit, as CompareOptions.IgnoreCase.
    private static CompareOptions GetCaseCompareOfComparisonCulture(StringComparison comparisonType)
        => (CompareOptions)((int)comparisonType & (int)CompareOptions.IgnoreCase);

    extension(string)
    {
        /// <summary><c>string.Create(IFormatProvider, ref DefaultInterpolatedStringHandler)</c>; the interpolation becomes a <see cref="FormattableString"/> here.</summary>
        public static string Create(IFormatProvider? provider, FormattableString formattable) => formattable.ToString(provider);
    }
}

internal static class EnumPolyfill
{
    extension(Enum)
    {
        public static bool IsDefined<TEnum>(TEnum value) where TEnum : struct, Enum => Enum.IsDefined(typeof(TEnum), value);
    }
}

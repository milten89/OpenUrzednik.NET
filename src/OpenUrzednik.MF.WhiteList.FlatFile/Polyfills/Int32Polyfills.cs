// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/Common/src/Polyfills/Int32Polyfills.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/Globalization/NumberFormatInfo.cs
// dotnet/runtime's own downlevel copy (src/libraries/Common/src/Polyfills/
// Int32Polyfills.cs): the span is parsed as a string by netstandard2.0's int.TryParse. Before it, .NET's check of the style
// (NumberFormatInfo.ValidateParseStyleInteger, src/libraries/System.Private.CoreLib/src/System/Globalization/NumberFormatInfo.cs), whose
// ArgumentException names the parameter, as .NET Framework's doesn't for a hex style with other flags. Limited: .NET Framework has no
// binary parsing, so a BinaryNumber style passes the check and is then refused by the parse (ArgumentException).
// tests/OpenUrzednik.MF.WhiteList.FlatFile.Tests/Polyfills/Int32PolyfillsTest.TryParse.cs runs .NET's tests of the member on it.
#if !NET
using System.Globalization;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// netstandard2.0 parses an <see cref="int"/> only from a <see cref="string"/>: this member gives it the span overload of .NET, so the
/// archive decoder's call site needs no <c>#if</c>. It runs once per archive, on an entry's name.
/// </summary>
internal static class Int32Polyfills
{
    // NumberStyles.AllowBinarySpecifier and BinaryNumber, .NET 8+.
    private const NumberStyles AllowBinarySpecifier = (NumberStyles)0x400;
    private const NumberStyles BinaryNumber = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite | AllowBinarySpecifier;

    private const NumberStyles InvalidNumberStyles = ~(NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite
                                                       | NumberStyles.AllowLeadingSign | NumberStyles.AllowTrailingSign
                                                       | NumberStyles.AllowParentheses | NumberStyles.AllowDecimalPoint
                                                       | NumberStyles.AllowThousands | NumberStyles.AllowExponent
                                                       | NumberStyles.AllowCurrencySymbol | NumberStyles.AllowHexSpecifier
                                                       | AllowBinarySpecifier);

    extension(int)
    {
        internal static bool TryParse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider, out int result)
        {
            ValidateParseStyleInteger(style);
            return int.TryParse(s.ToString(), style, provider, out result);
        }
    }

    private static void ValidateParseStyleInteger(NumberStyles style)
    {
        // Check for undefined flags or using AllowHexSpecifier/AllowBinarySpecifier each with anything other than AllowLeadingWhite/AllowTrailingWhite.
        if ((style & (InvalidNumberStyles | NumberStyles.AllowHexSpecifier | AllowBinarySpecifier)) != 0 &&
            (style & ~NumberStyles.HexNumber) != 0 &&
            (style & ~BinaryNumber) != 0)
        {
            ThrowInvalid(style);

            static void ThrowInvalid(NumberStyles value)
            {
                throw new ArgumentException(
                    (value & InvalidNumberStyles) != 0
                        ? "An undefined NumberStyles value is being used."
                        : "With the AllowHexSpecifier or AllowBinarySpecifier bit set in the enum bit field, the only other valid bits that can be combined into the enum value must be AllowLeadingWhite and AllowTrailingWhite.",
                    nameof(style));
            }
        }
    }
}
#endif

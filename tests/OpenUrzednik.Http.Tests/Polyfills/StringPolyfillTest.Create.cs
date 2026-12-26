// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/StringTests.cs
// .NET's tests of string.Create(IFormatProvider?, ref DefaultInterpolatedStringHandler), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/StringTests.cs:
// Create_InterpolatedString_ConstructsStringAndClearsBuilder, and the provider cases of
// System/Runtime/CompilerServices/DefaultInterpolatedStringHandlerTests.cs: AppendFormatted_String_ICustomFormatter and
// AppendFormatted_ReferenceTypes_CreateProviderFlowed). The polyfill takes a FormattableString, so the same call compiles on both: on
// net472 it runs src/Polyfills/BclPolyfills.cs, on .NET the BCL's member.
using System.Globalization;
using System.Text;

using Shouldly;

namespace OpenUrzednik.Http.Tests.Polyfills;

public partial class StringPolyfillTest
{
    [Fact]
    public void Create_Literal_ReturnsTheText()
    {
        // Act
        var text = string.Create(CultureInfo.InvariantCulture, $"hello");

        // Assert
        text.ShouldBe("hello");
    }

    [Fact]
    public void Create_CustomFormatter_FormatsEveryHoleThroughIt()
    {
        // Arrange
        var provider = new ConcatFormatter();
        var expected = new StringBuilder();
        var actual = new StringBuilder();
        foreach (var s in new[] { null, "", "a" })
        {
            expected.AppendFormat(provider, "{0}", s).AppendFormat(provider, "{0:X2}", s).AppendFormat(provider, "{0,3}", s).AppendFormat(provider, "{0,-3:X2}", s);

            // Act
            actual.Append(string.Create(provider, $"{s}{s:X2}{s,3}{s,-3:X2}"));
        }

        // Assert
        actual.ToString().ShouldBe(expected.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Create_FormattableHole_GetsTheProvider(bool nullProvider)
    {
        // Arrange
        IFormatProvider? provider = nullProvider ? null : new CultureInfo("en-US");
        var formattable = new RecordingFormattable();

        // Act
        _ = string.Create(provider, $"{formattable}{formattable:X2}");

        // Assert
        formattable.Providers.Count.ShouldBe(2);
        formattable.Providers.ShouldAllBe(p => ReferenceEquals(p, provider));
        formattable.Formats.ShouldBe([null, "X2"]);
    }

    private sealed class ConcatFormatter : IFormatProvider, ICustomFormatter
    {
        public object? GetFormat(Type? formatType) => formatType == typeof(ICustomFormatter) ? this : null;

        public string Format(string? format, object? arg, IFormatProvider? formatProvider) => format + " " + arg + formatProvider;
    }

    private sealed class RecordingFormattable : IFormattable
    {
        public List<IFormatProvider?> Providers { get; } = [];

        public List<string?> Formats { get; } = [];

        public string ToString(string? format, IFormatProvider? formatProvider)
        {
            Providers.Add(formatProvider);
            Formats.Add(format);
            return "x";
        }

        public override string ToString() => ToString(null, null);
    }
}

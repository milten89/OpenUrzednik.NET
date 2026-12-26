#if !NET
using Shouldly;

namespace OpenUrzednik.Core.Tests.Polyfills;

// TestCommon's string.Replace(string, string, StringComparison) for .NET Framework; .NET has its own.
public partial class StringPolyfillsTest
{
    [Theory]
    [InlineData("a-b-c", "-", "+", StringComparison.Ordinal, "a+b+c")]
    [InlineData("aXbxc", "x", "", StringComparison.OrdinalIgnoreCase, "abc")]
    [InlineData("{id}{id}", "{id}", "12", StringComparison.Ordinal, "1212")]
    [InlineData("abc", "X", "-", StringComparison.Ordinal, "abc")]
    public void Replace_OrdinalComparison_ReplacesEveryMatch(string value, string oldValue, string newValue, StringComparison comparison, string expected)
    {
        // Act
        var replaced = value.Replace(oldValue, newValue, comparison);

        // Assert
        replaced.ShouldBe(expected);
    }

    [Theory]
    [InlineData(StringComparison.CurrentCulture)]
    [InlineData(StringComparison.CurrentCultureIgnoreCase)]
    [InlineData(StringComparison.InvariantCulture)]
    [InlineData(StringComparison.InvariantCultureIgnoreCase)]
    public void Replace_CultureSensitiveComparison_ThrowsNotSupported(StringComparison comparison)
    {
        // Act & Assert
        Should.Throw<NotSupportedException>(() => "a\u00ADb".Replace("ab", "-", comparison));
    }
}
#endif

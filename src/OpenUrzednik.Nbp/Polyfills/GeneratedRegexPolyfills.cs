// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Text.RegularExpressions/src/System/Text/RegularExpressions/GeneratedRegexAttribute.cs
// GeneratedRegexAttribute's declaration from dotnet/runtime: the same attribute usage, constructors and properties, internal, without
// the [StringSyntax] annotations of the pattern (StringSyntaxAttribute is .NET 7+). The Iso4217Validator part below is the method the
// regex source generator writes on .NET, not runtime code.
#if !NET
using System.Text.RegularExpressions;

namespace System.Text.RegularExpressions
{
    /// <summary>netstandard2.0 has no regex source generator, so the attribute only keeps the .NET declarations compiling.</summary>
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Property, AllowMultiple = false, Inherited = false)]
    internal sealed class GeneratedRegexAttribute : Attribute
    {
        public GeneratedRegexAttribute(string pattern) : this(pattern, RegexOptions.None)
        {
        }

        public GeneratedRegexAttribute(string pattern, RegexOptions options) : this(pattern, options, Threading.Timeout.Infinite)
        {
        }

        public GeneratedRegexAttribute(string pattern, RegexOptions options, string cultureName) : this(pattern, options, Threading.Timeout.Infinite, cultureName)
        {
        }

        public GeneratedRegexAttribute(string pattern, RegexOptions options, int matchTimeoutMilliseconds) : this(pattern, options, matchTimeoutMilliseconds, string.Empty /* Empty string means Invariant culture */)
        {
        }

        public GeneratedRegexAttribute(string pattern, RegexOptions options, int matchTimeoutMilliseconds, string cultureName)
        {
            Pattern = pattern;
            Options = options;
            MatchTimeoutMilliseconds = matchTimeoutMilliseconds;
            CultureName = cultureName;
        }

        public string Pattern { get; }

        public RegexOptions Options { get; }

        public int MatchTimeoutMilliseconds { get; }

        public string CultureName { get; }
    }
}

namespace OpenUrzednik.Nbp.Validation
{
    // The part the regex source generator writes on .NET.
    internal sealed partial class Iso4217Validator
    {
        private static readonly Regex Iso4217CurrencyCode = new(Iso4217CurrencyCodePattern, RegexOptions.CultureInvariant);

        private static partial Regex Iso4217CurrencyCodeRegex() => Iso4217CurrencyCode;
    }
}
#endif

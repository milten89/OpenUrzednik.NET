#if !NET
using System.Globalization;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// netstandard2.0 parses an <see cref="int"/> only from a <see cref="string"/>: this member gives it the span overload of .NET, so the
/// archive decoder's call site needs no <c>#if</c>. It runs once per archive, on an entry's name.
/// </summary>
internal static class Int32Polyfills
{
    extension(int)
    {
        internal static bool TryParse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider, out int result)
            => int.TryParse(s.ToString(), style, provider, out result);
    }
}
#endif

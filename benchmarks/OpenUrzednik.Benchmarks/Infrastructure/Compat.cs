using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace OpenUrzednik.Benchmarks.Infrastructure;

/// <summary>
/// The overloads .NET has and .NET Framework (net472, net48, net481) doesn't, in one place, so the call sites build for both
/// without a <c>#if</c> each. On .NET they call the modern API the analyzers ask for; on .NET Framework the closest older one.
/// </summary>
internal static class Compat
{
    /// <summary>The first index of <paramref name="value"/>, ordinal; -1 when there is none.</summary>
    internal static int IndexOfOrdinal(this string text, char value)
#if NET
        => text.IndexOf(value, StringComparison.Ordinal);
#else
        => text.IndexOf(value);
#endif

    internal static bool ContainsChar(this string text, char value)
#if NET
        => text.Contains(value, StringComparison.Ordinal);
#else
        => text.IndexOf(value) >= 0;
#endif

    /// <summary><paramref name="text"/> with every <paramref name="oldValue"/> replaced, ordinal.</summary>
    internal static string ReplaceOrdinal(this string text, string oldValue, string newValue)
#if NET
        => text.Replace(oldValue, newValue, StringComparison.Ordinal);
#else
        => text.Replace(oldValue, newValue);
#endif

    /// <summary><paramref name="prefix"/> followed by the part of <paramref name="text"/> from <paramref name="start"/>.</summary>
    internal static string ConcatFrom(string prefix, string text, int start)
#if NET
        => string.Concat(prefix, text.AsSpan(start));
#else
        => prefix + text.Substring(start);
#endif

    /// <summary>Parses the digits of <paramref name="text"/> from <paramref name="start"/> to its end.</summary>
    internal static long ParseInt64From(string text, int start, NumberStyles style)
#if NET
        => long.Parse(text.AsSpan(start), style, CultureInfo.InvariantCulture);
#else
        => long.Parse(text.Substring(start), style, CultureInfo.InvariantCulture);
#endif

    internal static TEnum[] EnumValues<TEnum>()
        where TEnum : struct, Enum
#if NET
        => Enum.GetValues<TEnum>();
#else
        => (TEnum[])Enum.GetValues(typeof(TEnum));
#endif

    internal static TEnum ParseEnum<TEnum>(string text)
        where TEnum : struct, Enum
#if NET
        => Enum.Parse<TEnum>(text);
#else
        => (TEnum)Enum.Parse(typeof(TEnum), text);
#endif

    internal static Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
#if NET
        => File.ReadAllBytesAsync(path, cancellationToken);
#else
        => Task.Run(() => File.ReadAllBytes(path), cancellationToken);
#endif

    internal static Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken = default)
#if NET
        => File.ReadAllTextAsync(path, cancellationToken);
#else
        => Task.Run(() => File.ReadAllText(path), cancellationToken);
#endif

    internal static Task WriteAllBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
#if NET
        => File.WriteAllBytesAsync(path, bytes, cancellationToken);
#else
        => Task.Run(() => File.WriteAllBytes(path, bytes), cancellationToken);
#endif

    internal static Task WriteAllTextAsync(string path, string text, CancellationToken cancellationToken = default)
#if NET
        => File.WriteAllTextAsync(path, text, cancellationToken);
#else
        => Task.Run(() => File.WriteAllText(path, text), cancellationToken);
#endif

    internal static Task WriteAllTextAsync(string path, string text, Encoding encoding, CancellationToken cancellationToken = default)
#if NET
        => File.WriteAllTextAsync(path, text, encoding, cancellationToken);
#else
        => Task.Run(() => File.WriteAllText(path, text, encoding), cancellationToken);
#endif

    internal static Task WaitForExitAsync(Process process)
#if NET
        => process.WaitForExitAsync();
#else
        => Task.Run(process.WaitForExit);
#endif

    internal static Task<byte[]> ComputeHashAsync(System.Security.Cryptography.HashAlgorithm algorithm, Stream stream)
#if NET
        => algorithm.ComputeHashAsync(stream);
#else
        => Task.Run(() => algorithm.ComputeHash(stream));
#endif

    internal static byte[] Sha256(byte[] bytes)
    {
#if NET
        return System.Security.Cryptography.SHA256.HashData(bytes);
#else
        using var sha = System.Security.Cryptography.SHA256.Create();
        return sha.ComputeHash(bytes);
#endif
    }

    internal static byte[] Sha512(byte[] bytes)
    {
#if NET
        return System.Security.Cryptography.SHA512.HashData(bytes);
#else
        using var sha = System.Security.Cryptography.SHA512.Create();
        return sha.ComputeHash(bytes);
#endif
    }

    /// <summary>The first <paramref name="length"/> characters of <paramref name="text"/> followed by <paramref name="suffix"/>.</summary>
    internal static string ConcatPrefix(string text, int length, string suffix)
#if NET
        => string.Concat(text.AsSpan(0, length), suffix);
#else
        => text.Substring(0, length) + suffix;
#endif
}

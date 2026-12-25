#if !NET
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

// In namespace OpenUrzednik.Benchmarks, which holds every benchmark: C# looks up extensions from the innermost namespace outwards, so
// these members win over the package's internal polyfills the project sees through InternalsVisibleTo instead of clashing with them
// (CS0121).
namespace OpenUrzednik.Benchmarks;

/// <summary>
/// The members .NET has and .NET Framework (net472, net48, net481) doesn't, with the .NET names, so the call sites build for both without
/// a <c>#if</c> each. Each does what the closest older API does; the benchmarks use them outside the measured code.
/// </summary>
internal static class FrameworkPolyfills
{
    private const string OrdinalOnly = "The benchmarks' polyfills of the string methods with a StringComparison support only StringComparison.Ordinal.";

    // A char search is ordinal, as .NET's overloads with StringComparison.Ordinal; the benchmarks search ordinally only.
    public static int IndexOf(this string text, char value, StringComparison comparisonType)
        => comparisonType == StringComparison.Ordinal ? text.IndexOf(value) : throw new NotSupportedException(OrdinalOnly);

    public static bool Contains(this string text, char value, StringComparison comparisonType) => text.IndexOf(value, comparisonType) >= 0;

    // .NET Framework's Replace is ordinal.
    public static string Replace(this string text, string oldValue, string? newValue, StringComparison comparisonType)
        => comparisonType == StringComparison.Ordinal ? text.Replace(oldValue, newValue) : throw new NotSupportedException(OrdinalOnly);

    extension(string)
    {
        public static string Concat(ReadOnlySpan<char> str0, ReadOnlySpan<char> str1) => string.Concat(str0.ToString(), str1.ToString());
    }

    extension(long)
    {
        public static long Parse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider) => long.Parse(s.ToString(), style, provider);
    }

    extension(Enum)
    {
        public static TEnum[] GetValues<TEnum>()
            where TEnum : struct, Enum
            => (TEnum[])Enum.GetValues(typeof(TEnum));

        public static TEnum Parse<TEnum>(string value)
            where TEnum : struct, Enum
            => (TEnum)Enum.Parse(typeof(TEnum), value);
    }

    extension(File)
    {
        public static Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
            => Task.Run(() => File.ReadAllBytes(path), cancellationToken);

        public static Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken = default)
            => Task.Run(() => File.ReadAllText(path), cancellationToken);

        public static Task WriteAllBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
            => Task.Run(() => File.WriteAllBytes(path, bytes), cancellationToken);

        public static Task WriteAllTextAsync(string path, string? contents, CancellationToken cancellationToken = default)
            => Task.Run(() => File.WriteAllText(path, contents), cancellationToken);

        public static Task WriteAllTextAsync(string path, string? contents, Encoding encoding, CancellationToken cancellationToken = default)
            => Task.Run(() => File.WriteAllText(path, contents, encoding), cancellationToken);
    }

    public static Task WaitForExitAsync(this Process process, CancellationToken cancellationToken = default)
        => Task.Run(process.WaitForExit, cancellationToken);

    public static Task<byte[]> ComputeHashAsync(this HashAlgorithm algorithm, Stream inputStream, CancellationToken cancellationToken = default)
        => Task.Run(() => algorithm.ComputeHash(inputStream), cancellationToken);
}

/// <summary>The one-shot SHA-256 method .NET has and .NET Framework doesn't (its own class: both blocks declare <c>HashData(byte[])</c>).</summary>
internal static class Sha256Polyfills
{
    extension(SHA256)
    {
        public static byte[] HashData(byte[] source)
        {
            using var sha = SHA256.Create();
            return sha.ComputeHash(source);
        }
    }
}

/// <summary>The one-shot SHA-512 method .NET has and .NET Framework doesn't.</summary>
internal static class Sha512Polyfills
{
    extension(SHA512)
    {
        public static byte[] HashData(byte[] source)
        {
            using var sha = SHA512.Create();
            return sha.ComputeHash(source);
        }
    }
}
#endif

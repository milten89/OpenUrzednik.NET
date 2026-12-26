// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/String.Searching.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/String.Manipulation.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/Int64.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/Globalization/NumberFormatInfo.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/Enum.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/IO/File.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Diagnostics.Process/src/System/Diagnostics/Process.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Security.Cryptography/src/System/Security/Cryptography/HashAlgorithm.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Security.Cryptography/src/System/Security/Cryptography/SHA256.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Security.Cryptography/src/System/Security/Cryptography/SHA512.cs
// Ported from dotnet/runtime, for .NET Framework (net472, net48, net481), with the closest
// public APIs .NET Framework has:
// - string.IndexOf(char, StringComparison), Contains(char, StringComparison), Replace(string, string?, StringComparison) and
//   Concat(ReadOnlySpan<char>, ReadOnlySpan<char>) (src/libraries/System.Private.CoreLib/src/System/String.Searching.cs and
//   String.Manipulation.cs). Limited: Replace with a culture-sensitive comparison needs the length of each match, which .NET reads from
//   CompareInfo.IndexOf(…, out int matchLength) and .NET Framework can't report, so those comparisons throw NotSupportedException.
// - long.Parse(ReadOnlySpan<char>, NumberStyles, IFormatProvider?) (src/libraries/System.Private.CoreLib/src/System/Int64.cs): .NET's
//   check of the style (NumberFormatInfo.ValidateParseStyleInteger), then .NET Framework's parser on a string. Limited: .NET Framework
//   has no binary parsing, so a BinaryNumber style passes the check and its parser then refuses it (ArgumentException).
// - Enum.GetValues<TEnum>() and Enum.Parse<TEnum>(string) (src/libraries/System.Private.CoreLib/src/System/Enum.cs): the non-generic
//   methods, which return and parse the same values.
// - File.ReadAllBytesAsync, ReadAllTextAsync, WriteAllBytesAsync and WriteAllTextAsync (src/libraries/System.Private.CoreLib/src/
//   System/IO/File.cs): the same argument checks in the same order, a cancelled token gives a cancelled task before any work, and
//   ReadAllBytesAsync opens the file before it returns. The reads and writes are .NET Framework's synchronous File methods on the
//   thread pool (the same encodings), so a token cancelled after the start doesn't stop them.
// - Process.WaitForExitAsync(CancellationToken) (src/libraries/System.Diagnostics.Process/src/System/Diagnostics/Process.cs): the same
//   flow over the public Exited event. Limited: .NET then waits for the redirected output's end asynchronously and cancellably through
//   internals; here .NET Framework's WaitForExit(), which waits for the same end, runs once the process has exited.
// - HashAlgorithm.ComputeHashAsync(Stream, CancellationToken) (src/libraries/System.Security.Cryptography/src/System/Security/
//   Cryptography/HashAlgorithm.cs): the same pooled read loop, with the public TransformBlock and TransformFinalBlock in place of the
//   protected HashCore and HashFinal.
// - SHA256.HashData(byte[]) and SHA512.HashData(byte[]) (src/libraries/System.Security.Cryptography/src/System/Security/Cryptography/
//   SHA256.cs and SHA512.cs): a one-shot instance's ComputeHash.
// The instance is checked for null, where .NET's instance methods throw NullReferenceException. tests/OpenUrzednik.Core.Tests/Benchmarks
// links this file and runs .NET's tests of these members on it (net472) and on the BCL (.NET).
#if !NET
using System.Buffers;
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
/// a <c>#if</c> each. The benchmarks use them outside the measured code.
/// </summary>
internal static class FrameworkPolyfills
{
    private const string UnsupportedComparison = "The string comparison type passed in is currently not supported.";

    // NumberStyles.AllowBinarySpecifier and BinaryNumber, .NET 8+.
    private const NumberStyles AllowBinarySpecifier = (NumberStyles)0x400;
    private const NumberStyles BinaryNumber = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite | AllowBinarySpecifier;

    private const NumberStyles InvalidNumberStyles = ~(NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite
                                                       | NumberStyles.AllowLeadingSign | NumberStyles.AllowTrailingSign
                                                       | NumberStyles.AllowParentheses | NumberStyles.AllowDecimalPoint
                                                       | NumberStyles.AllowThousands | NumberStyles.AllowExponent
                                                       | NumberStyles.AllowCurrencySymbol | NumberStyles.AllowHexSpecifier
                                                       | AllowBinarySpecifier);

    public static int IndexOf(this string text, char value, StringComparison comparisonType)
    {
        if (text is null)
            throw new ArgumentNullException(nameof(text));

        return comparisonType switch
        {
            StringComparison.CurrentCulture or StringComparison.CurrentCultureIgnoreCase => CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, value, GetCaseCompareOfComparisonCulture(comparisonType)),
            StringComparison.InvariantCulture or StringComparison.InvariantCultureIgnoreCase => CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, value, GetCaseCompareOfComparisonCulture(comparisonType)),
            StringComparison.Ordinal => text.IndexOf(value),
            StringComparison.OrdinalIgnoreCase => CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, value, CompareOptions.OrdinalIgnoreCase),
            _ => throw new ArgumentException(UnsupportedComparison, nameof(comparisonType)),
        };
    }

    public static bool Contains(this string text, char value, StringComparison comparisonType) => text.IndexOf(value, comparisonType) != -1;

    public static string Replace(this string text, string oldValue, string? newValue, StringComparison comparisonType)
    {
        if (text is null)
            throw new ArgumentNullException(nameof(text));

        switch (comparisonType)
        {
            case StringComparison.CurrentCulture:
            case StringComparison.CurrentCultureIgnoreCase:
            case StringComparison.InvariantCulture:
            case StringComparison.InvariantCultureIgnoreCase:
                ThrowIfNullOrEmpty(oldValue, nameof(oldValue));
                throw new NotSupportedException("The benchmarks' polyfill of string.Replace supports only the ordinal comparisons: .NET Framework can't report the length of a culture-sensitive match.");

            case StringComparison.Ordinal:
                return text.Replace(oldValue, newValue);

            case StringComparison.OrdinalIgnoreCase:
                return ReplaceCore(text, oldValue, newValue, CultureInfo.InvariantCulture.CompareInfo, CompareOptions.OrdinalIgnoreCase);

            default:
                throw new ArgumentException(UnsupportedComparison, nameof(comparisonType));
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

    extension(long)
    {
        public static long Parse(ReadOnlySpan<char> s, NumberStyles style = NumberStyles.Integer, IFormatProvider? provider = null)
        {
            ValidateParseStyleInteger(style);
            return long.Parse(s.ToString(), style, provider);
        }
    }

    extension(Enum)
    {
        public static TEnum[] GetValues<TEnum>()
            where TEnum : struct, Enum
            => (TEnum[])Enum.GetValues(typeof(TEnum));

        public static TEnum Parse<TEnum>(string value)
            where TEnum : struct
            => (TEnum)Enum.Parse(typeof(TEnum), value);
    }

    extension(File)
    {
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "ReadAllBytesCoreAsync owns the stream and disposes it.")]
        [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP001:Dispose created", Justification = "ReadAllBytesCoreAsync owns the stream and disposes it.")]
        public static Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
                return Task.FromCanceled<byte[]>(cancellationToken);

            // .NET's OpenHandle: its argument check, then an invalid path or a missing file throws here, before a task exists.
            ThrowIfNullOrEmpty(path, nameof(path));
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
            return ReadAllBytesCoreAsync(stream, cancellationToken);
        }

        public static Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken = default)
        {
            ThrowIfNullOrEmpty(path, nameof(path));
            return cancellationToken.IsCancellationRequested
                ? Task.FromCanceled<string>(cancellationToken)
                : Task.Run(() => File.ReadAllText(path), cancellationToken);
        }

        public static Task WriteAllBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
        {
            if (bytes is null)
                throw new ArgumentNullException(nameof(bytes));

            ThrowIfNullOrEmpty(path, nameof(path));
            return cancellationToken.IsCancellationRequested
                ? Task.FromCanceled(cancellationToken)
                : Task.Run(() => File.WriteAllBytes(path, bytes), cancellationToken);
        }

        // .NET Framework's File.WriteAllText(string, string) writes UTF-8 without a byte order mark, as .NET's UTF8NoBOM.
        public static Task WriteAllTextAsync(string path, string? contents, CancellationToken cancellationToken = default)
        {
            ThrowIfNullOrEmpty(path, nameof(path));
            return cancellationToken.IsCancellationRequested
                ? Task.FromCanceled(cancellationToken)
                : Task.Run(() => File.WriteAllText(path, contents), cancellationToken);
        }

        public static Task WriteAllTextAsync(string path, string? contents, Encoding encoding, CancellationToken cancellationToken = default)
        {
            ThrowIfNullOrEmpty(path, nameof(path));
            if (encoding is null)
                throw new ArgumentNullException(nameof(encoding));

            return cancellationToken.IsCancellationRequested
                ? Task.FromCanceled(cancellationToken)
                : Task.Run(() => File.WriteAllText(path, contents, encoding), cancellationToken);
        }
    }

    public static async Task WaitForExitAsync(this Process process, CancellationToken cancellationToken = default)
    {
        if (process is null)
            throw new ArgumentNullException(nameof(process));

        // .NET checks Associated first; .NET Framework's HasExited throws the same InvalidOperationException for a Process with no
        // process behind it.
        if (!process.HasExited)
        {
            // Early out for cancellation before doing more expensive work
            cancellationToken.ThrowIfCancellationRequested();
        }

        try
        {
            process.EnableRaisingEvents = true;
        }
        catch (InvalidOperationException)
        {
            // If the process has exited, our work is done, otherwise bubble the exception up to the user
            if (process.HasExited)
            {
                WaitUntilOutputEof(process);
                return;
            }

            throw;
        }

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Handler(object? sender, EventArgs e) => tcs.TrySetResult(true);
        process.Exited += Handler;

        try
        {
            if (!process.HasExited)
            {
                using (cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken)))
                {
                    await tcs.Task.ConfigureAwait(false);
                }
            }

            // Wait until output streams have been drained
            WaitUntilOutputEof(process);
        }
        finally
        {
            process.Exited -= Handler;
        }

        // The process has exited: .NET Framework's WaitForExit() returns once the redirected output and error have ended.
        static void WaitUntilOutputEof(Process process) => process.WaitForExit();
    }

    public static Task<byte[]> ComputeHashAsync(this HashAlgorithm algorithm, Stream inputStream, CancellationToken cancellationToken = default)
    {
        if (algorithm is null)
            throw new ArgumentNullException(nameof(algorithm));

        if (inputStream is null)
            throw new ArgumentNullException(nameof(inputStream));

        // .NET's ObjectDisposedException.ThrowIf(_disposed, this): the flag is private, and .NET Framework's TransformBlock checks it,
        // so an empty block throws for a disposed instance before a task exists and adds nothing to the hash.
        algorithm.TransformBlock([], 0, 0, null, 0);
        return ComputeHashAsyncCore(algorithm, inputStream, cancellationToken);
    }

    private static async Task<byte[]> ComputeHashAsyncCore(HashAlgorithm algorithm, Stream inputStream, CancellationToken cancellationToken)
    {
        // Use ArrayPool.Shared instead of CryptoPool because the array is passed out.
        var rented = ArrayPool<byte>.Shared.Rent(4096);
        var clearLimit = 0;
        int bytesRead;

        while ((bytesRead = await inputStream.ReadAsync(rented, 0, rented.Length, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (bytesRead > clearLimit)
                clearLimit = bytesRead;

            algorithm.TransformBlock(rented, 0, bytesRead, null, 0);
        }

        Array.Clear(rented, 0, clearLimit);
        ArrayPool<byte>.Shared.Return(rented, clearArray: false);

        // CaptureHashCodeAndReinitialize: the final hash, a copy of it (Hash returns one), then Initialize.
        algorithm.TransformFinalBlock([], 0, 0);
        var hash = algorithm.Hash!;
        algorithm.Initialize();
        return hash;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "ReadAllBytesAsync opened the stream for this method and handed it over.")]
    private static async Task<byte[]> ReadAllBytesCoreAsync(FileStream stream, CancellationToken cancellationToken)
    {
        using (stream)
        {
            using var bytes = new MemoryStream();
            await stream.CopyToAsync(bytes, 81920, cancellationToken).ConfigureAwait(false);
            return bytes.ToArray();
        }
    }

    private static CompareOptions GetCaseCompareOfComparisonCulture(StringComparison comparisonType)
        => (CompareOptions)((int)comparisonType & (int)CompareOptions.IgnoreCase);

    // .NET's ReplaceCore for an ordinal-ignore-case search, where every match is as long as oldValue. It returns the instance itself
    // when nothing matches, as .NET's does.
    private static string ReplaceCore(string text, string oldValue, string? newValue, CompareInfo compareInfo, CompareOptions options)
    {
        ThrowIfNullOrEmpty(oldValue, nameof(oldValue));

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

    private static void ValidateParseStyleInteger(NumberStyles style)
    {
        // Check for undefined flags or using AllowHexSpecifier/AllowBinarySpecifier each with anything other than AllowLeadingWhite/AllowTrailingWhite.
        if ((style & (InvalidNumberStyles | NumberStyles.AllowHexSpecifier | AllowBinarySpecifier)) != 0 &&
            (style & ~NumberStyles.HexNumber) != 0 &&
            (style & ~BinaryNumber) != 0)
        {
            throw new ArgumentException(
                (style & InvalidNumberStyles) != 0
                    ? "An undefined NumberStyles value is being used."
                    : "With the AllowHexSpecifier or AllowBinarySpecifier bit set in the enum bit field, the only other valid bits that can be combined into the enum value must be AllowLeadingWhite and AllowTrailingWhite.",
                nameof(style));
        }
    }

    // ArgumentException.ThrowIfNullOrEmpty's checks and messages.
    private static void ThrowIfNullOrEmpty(string? argument, string paramName)
    {
        if (argument is null)
            throw new ArgumentNullException(paramName);

        if (argument.Length == 0)
            throw new ArgumentException("The value cannot be an empty string.", paramName);
    }
}

/// <summary>The one-shot SHA-256 method .NET has and .NET Framework doesn't (its own class: both blocks declare <c>HashData(byte[])</c>).</summary>
internal static class Sha256Polyfills
{
    extension(SHA256)
    {
        public static byte[] HashData(byte[] source)
        {
            if (source is null)
                throw new ArgumentNullException(nameof(source));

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
            if (source is null)
                throw new ArgumentNullException(nameof(source));

            using var sha = SHA512.Create();
            return sha.ComputeHash(source);
        }
    }
}
#endif

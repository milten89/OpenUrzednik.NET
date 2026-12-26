// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/Microsoft.Bcl.TimeProvider/src/System/Threading/Tasks/TimeProviderTaskExtensions.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/Threading/CancellationTokenSource.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/IO/File.cs
// Ported from dotnet/runtime, for .NET Framework:
// - Task.Delay(TimeSpan, TimeProvider, CancellationToken) is Microsoft.Bcl.TimeProvider's downlevel implementation
//   (src/libraries/Microsoft.Bcl.TimeProvider/src/System/Threading/Tasks/TimeProviderTaskExtensions.cs), which TestCommon gets with
//   Microsoft.Extensions.TimeProvider.Testing.
// - CancellationTokenSource.CancelAsync (src/libraries/System.Private.CoreLib/src/System/Threading/CancellationTokenSource.cs): a
//   disposed source gives a faulted task and the callbacks' exceptions fault the returned task, as on .NET. Limited: .NET requests
//   cancellation synchronously and runs the callbacks on the thread pool, which needs the source's internals; .NET Framework's public
//   API requests cancellation only through Cancel, which runs the callbacks before it returns.
// - File.ReadAllBytesAsync, ReadAllTextAsync, WriteAllBytesAsync and WriteAllTextAsync (src/libraries/System.Private.CoreLib/src/
//   System/IO/File.cs): the same argument checks in the same order, a cancelled token gives a cancelled task before any work, and
//   ReadAllBytesAsync opens the file before it returns, as .NET's does. The reads and writes are .NET Framework's synchronous File
//   methods on the thread pool (the same encodings: UTF-8 with BOM detection to read, UTF-8 without a BOM to write), so a token
//   cancelled after the start doesn't stop them, which is enough for test files.
// tests/OpenUrzednik.Core.Tests/Polyfills runs .NET's tests of these members on them (net472) and on the BCL (.NET).
#if !NET
namespace System.Threading
{
    /// <summary>Members .NET has and .NET Framework doesn't; the tests use the .NET names on every target.</summary>
    [Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "C# 14 compiles each extension block into a nested marker type of this class; CA1034 reports that generated type, not a nested type the code declares.")]
    public static class CancellationPolyfills
    {
        extension(Task)
        {
            // As on .NET, a null time provider throws at once, not in the returned task.
            public static Task Delay(TimeSpan delay, TimeProvider timeProvider, CancellationToken cancellationToken = default)
                => TimeProviderTaskExtensions.Delay(timeProvider, delay, cancellationToken);
        }

        public static Task CancelAsync(this CancellationTokenSource source)
        {
            ArgumentNullException.ThrowIfNull(source);
            try
            {
                source.Cancel();
            }
            catch (ObjectDisposedException exception)
            {
                return Task.FromException(exception);
            }
            catch (AggregateException exception)
            {
                return Task.FromException(exception);
            }

            return Task.CompletedTask;
        }
    }
}

namespace System.IO
{
    /// <summary>The asynchronous <see cref="File"/> methods .NET has and .NET Framework doesn't (see the file's header).</summary>
    [Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "C# 14 compiles each extension block into a nested marker type of this class; CA1034 reports that generated type, not a nested type the code declares.")]
    public static class FilePolyfills
    {
        extension(File)
        {
            [Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "ReadAllBytesCoreAsync owns the stream and disposes it.")]
            [Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP001:Dispose created", Justification = "ReadAllBytesCoreAsync owns the stream and disposes it.")]
            public static Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
            {
                if (cancellationToken.IsCancellationRequested)
                    return Task.FromCanceled<byte[]>(cancellationToken);

                // .NET's OpenHandle: its argument check (FileStreamHelpers.ValidateArguments), then an invalid path or a missing file
                // throws here, before a task exists.
                ArgumentException.ThrowIfNullOrEmpty(path);
                var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
                return ReadAllBytesCoreAsync(stream, cancellationToken);
            }

            public static Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken = default)
            {
                ArgumentException.ThrowIfNullOrEmpty(path);
                return cancellationToken.IsCancellationRequested
                    ? Task.FromCanceled<string>(cancellationToken)
                    : Task.Run(() => File.ReadAllText(path), cancellationToken);
            }

            public static Task WriteAllBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
            {
                ArgumentNullException.ThrowIfNull(bytes);
                ArgumentException.ThrowIfNullOrEmpty(path);
                return cancellationToken.IsCancellationRequested
                    ? Task.FromCanceled(cancellationToken)
                    : Task.Run(() => File.WriteAllBytes(path, bytes), cancellationToken);
            }

            public static Task WriteAllTextAsync(string path, string? contents, CancellationToken cancellationToken = default)
            {
                ArgumentException.ThrowIfNullOrEmpty(path);
                return cancellationToken.IsCancellationRequested
                    ? Task.FromCanceled(cancellationToken)
                    : Task.Run(() => File.WriteAllText(path, contents), cancellationToken);
            }
        }

        [Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "ReadAllBytesAsync opened the stream for this method and handed it over.")]
        private static async Task<byte[]> ReadAllBytesCoreAsync(FileStream stream, CancellationToken cancellationToken)
        {
            using (stream)
            {
                using var bytes = new MemoryStream();
                await stream.CopyToAsync(bytes, 81920, cancellationToken).ConfigureAwait(false);
                return bytes.ToArray();
            }
        }
    }
}
#endif

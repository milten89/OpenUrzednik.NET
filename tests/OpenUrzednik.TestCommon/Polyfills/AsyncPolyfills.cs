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
            {
                ArgumentNullException.ThrowIfNull(timeProvider);
                return DelayCoreAsync(delay, timeProvider, cancellationToken);
            }
        }

        private static async Task DelayCoreAsync(TimeSpan delay, TimeProvider timeProvider, CancellationToken cancellationToken)
        {
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var timer = timeProvider.CreateTimer(_ => completion.TrySetResult(true), null, delay, Timeout.InfiniteTimeSpan);
            using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
            await completion.Task.ConfigureAwait(false);
        }

        public static Task CancelAsync(this CancellationTokenSource source)
        {
            ArgumentNullException.ThrowIfNull(source);
            source.Cancel();
            return Task.CompletedTask;
        }
    }
}

namespace System.IO
{
    /// <summary>
    /// The asynchronous <see cref="File"/> methods .NET has and .NET Framework doesn't. As on .NET, an invalid argument throws at
    /// once, a cancelled token gives a cancelled task (<see cref="TaskCanceledException"/> when awaited) and a file-system error a
    /// faulted one; the work itself runs synchronously on the thread pool, which is enough for test files.
    /// </summary>
    [Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "C# 14 compiles each extension block into a nested marker type of this class; CA1034 reports that generated type, not a nested type the code declares.")]
    public static class FilePolyfills
    {
        extension(File)
        {
            public static Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
            {
                ArgumentException.ThrowIfNullOrEmpty(path);
                return Task.Run(() => File.ReadAllBytes(path), cancellationToken);
            }

            public static Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken = default)
            {
                ArgumentException.ThrowIfNullOrEmpty(path);
                return Task.Run(() => File.ReadAllText(path), cancellationToken);
            }

            public static Task WriteAllBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
            {
                ArgumentException.ThrowIfNullOrEmpty(path);
                ArgumentNullException.ThrowIfNull(bytes);
                return Task.Run(() => File.WriteAllBytes(path, bytes), cancellationToken);
            }

            public static Task WriteAllTextAsync(string path, string? contents, CancellationToken cancellationToken = default)
            {
                ArgumentException.ThrowIfNullOrEmpty(path);
                return Task.Run(() => File.WriteAllText(path, contents), cancellationToken);
            }
        }
    }
}
#endif

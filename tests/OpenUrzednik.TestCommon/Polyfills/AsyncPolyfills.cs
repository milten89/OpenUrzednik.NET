#if !NET
namespace System.Threading
{
    /// <summary>Members .NET has and .NET Framework doesn't; the tests use the .NET names on every target.</summary>
    public static class CancellationPolyfills
    {
        extension(Task)
        {
            public static async Task Delay(TimeSpan delay, TimeProvider timeProvider, CancellationToken cancellationToken = default)
            {
                var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using var timer = timeProvider.CreateTimer(_ => completion.TrySetResult(true), null, delay, Timeout.InfiniteTimeSpan);
                using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
                await completion.Task.ConfigureAwait(false);
            }
        }

        public static Task CancelAsync(this CancellationTokenSource source)
        {
            source.Cancel();
            return Task.CompletedTask;
        }
    }
}

namespace System.IO
{
    /// <summary>The asynchronous <see cref="File"/> methods .NET has and .NET Framework doesn't; they run synchronously there, which is enough for test files.</summary>
    public static class FilePolyfills
    {
        extension(File)
        {
            public static Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(File.ReadAllBytes(path));
            }

            public static Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(File.ReadAllText(path));
            }

            public static Task WriteAllBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                File.WriteAllBytes(path, bytes);
                return Task.CompletedTask;
            }

            public static Task WriteAllTextAsync(string path, string? contents, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                File.WriteAllText(path, contents);
                return Task.CompletedTask;
            }
        }
    }
}
#endif

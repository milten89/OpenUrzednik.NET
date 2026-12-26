#if !NET
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Mime;
using System.Runtime.InteropServices;

// Same namespace as the executor, so the call sites need no #if.
namespace OpenUrzednik.Http.Infrastructure;

/// <summary>
/// netstandard2.0 has no cancellation token on these reads. The token stops the wait, so the request deadline still
/// applies, but the read itself goes on in the background until the response is disposed. .NET Framework's network streams also ignore
/// the token once a read has started, so the stream reads wait through the same bound. It also lacks the span overload of
/// <c>string.Concat</c>, the memory overload of <c>Stream.WriteAsync</c>, <c>HttpStatusCode.TooManyRequests</c> and
/// <c>MediaTypeNames.Application.Json</c>.
/// </summary>
internal static class HttpPolyfills
{
    [SuppressMessage("Reliability", "CA2016:Forward the 'CancellationToken' parameter to methods", Justification = "This is the polyfill of ReadAsStreamAsync(CancellationToken): netstandard2.0's HttpContent has only the token-less overload, so passing the token would make the method call itself. CA2016 fires only where this file compiles against .NET's HttpContent (the netstandard-branch test host).")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "The stream is returned: WaitAsync completes with the read's own result.")]
    internal static Task<Stream> ReadAsStreamAsync(this HttpContent content, CancellationToken cancellationToken)
        => content.ReadAsStreamAsync().WaitAsync(cancellationToken);

    internal static Task<int> ReadAsync(this StreamReader reader, Memory<char> buffer, CancellationToken cancellationToken)
    {
        if (!MemoryMarshal.TryGetArray<char>(buffer, out var segment))
            throw new ArgumentException("The buffer must be backed by an array.", nameof(buffer));

        return reader.ReadAsync(segment.Array!, segment.Offset, segment.Count).WaitAsync(cancellationToken);
    }

    internal static Task<int> ReadAsync(this Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (!MemoryMarshal.TryGetArray<byte>(buffer, out var segment))
            throw new ArgumentException("The buffer must be backed by an array.", nameof(buffer));

        return stream.ReadAsync(segment.Array!, segment.Offset, segment.Count, cancellationToken).WaitAsync(cancellationToken);
    }

    // A download's writes to the caller's destination: the stream's own array overload, without WaitAsync, so a write is never abandoned.
    internal static Task WriteAsync(this Stream stream, ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken)
    {
        if (!MemoryMarshal.TryGetArray(buffer, out var segment))
            throw new ArgumentException("The buffer must be backed by an array.", nameof(buffer));

        return stream.WriteAsync(segment.Array!, segment.Offset, segment.Count, cancellationToken);
    }

    internal static async Task<T> WaitAsync<T>(this Task<T> task, CancellationToken cancellationToken)
    {
        if (!cancellationToken.CanBeCanceled || task.IsCompleted)
            return await task.ConfigureAwait(false);

        var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using (cancellationToken.Register(static state => ((TaskCompletionSource<bool>)state!).TrySetResult(true), cancelled))
        {
            if (await Task.WhenAny(task, cancelled.Task).ConfigureAwait(false) != task)
            {
                // Observe a later failure of the abandoned read, so it isn't reported as unobserved.
                _ = task.ContinueWith(static t => _ = t.Exception, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                throw new OperationCanceledException(cancellationToken);
            }
        }

        return await task.ConfigureAwait(false);
    }

    extension(HttpStatusCode)
    {
        /// <summary><c>HttpStatusCode.TooManyRequests</c> (429).</summary>
        internal static HttpStatusCode TooManyRequests => (HttpStatusCode)429;
    }

    extension(MediaTypeNames.Application)
    {
        /// <summary><c>MediaTypeNames.Application.Json</c>.</summary>
        internal static string Json => "application/json";
    }

    extension(string)
    {
        /// <summary><c>string.Concat(ReadOnlySpan&lt;char&gt;, ReadOnlySpan&lt;char&gt;)</c>, for the executor's display paths.</summary>
        internal static string Concat(ReadOnlySpan<char> first, ReadOnlySpan<char> second)
        {
            var chars = new char[first.Length + second.Length];
            first.CopyTo(chars);
            second.CopyTo(chars.AsSpan(first.Length));
            return new string(chars);
        }
    }
}
#endif

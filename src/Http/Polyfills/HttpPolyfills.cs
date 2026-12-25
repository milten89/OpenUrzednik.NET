// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/String.Manipulation.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/Common/src/Polyfills/StreamMemoryPolyfills.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/IO/StreamReader.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Net.Primitives/src/System/Net/HttpStatusCode.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Net.Mail/src/System/Net/Mime/MediaTypeNames.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/Task_T.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/Task.cs
// Parts are ported from dotnet/runtime: string.Concat(ReadOnlySpan<char>,
// ReadOnlySpan<char>) (src/libraries/System.Private.CoreLib/src/System/String.Manipulation.cs, with a char array in place of
// FastAllocateString), Stream.WriteAsync(ReadOnlyMemory<byte>, CancellationToken) (dotnet/runtime's own downlevel copy,
// src/libraries/Common/src/Polyfills/StreamMemoryPolyfills.cs), the fallback for a buffer that no array backs (the same file) and
// StreamReader.ReadAsync(Memory<char>, CancellationToken)'s check of a cancelled token (src/libraries/System.Private.CoreLib/src/System/
// IO/StreamReader.cs). Limited on purpose: the reads also wait through WaitAsync (see the summary below), which .NET's don't.
// Task<TResult>.WaitAsync(CancellationToken) is .NET's own (src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/Task_T.cs
// and Task.cs's CancellationPromise, without the timer an infinite timeout doesn't need), on public APIs, and it also observes a later
// fault of the task it abandons (see CancellationPromise below). tests/OpenUrzednik.Http.Tests/Infrastructure/HttpPolyfillsTest.*.cs
// runs .NET's tests of these members on them.
#if !NET
using System.Buffers;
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

    // A read the token abandons may still write into its buffer later, so a buffer that no array backs is read through an array of its
    // own (never a pooled one, which a later renter would share with the abandoned read) and copied once the read completes.
    internal static ValueTask<int> ReadAsync(this StreamReader reader, Memory<char> buffer, CancellationToken cancellationToken)
    {
        // .NET's StreamReader.ReadAsync(Memory<char>, CancellationToken): a closed reader throws, then a read still in progress throws
        // (CheckAsyncTaskInProgress), then a cancelled token cancels before the read starts. .NET's checks read private fields; the public
        // sign of a closed reader is the null BaseStream that .NET Framework's StreamReader leaves (the same check its ReadAsync(char[],
        // int, int) makes, with the in-progress one, so a token that isn't cancelled gets both there). A reader opened with leaveOpen
        // keeps its stream, and modern .NET keeps it in every case: such a closed reader with a cancelled token cancels here instead of
        // throwing. The in-progress check has no public sign: after a read the token abandoned, a cancelled token gives a canceled task
        // here, where .NET throws InvalidOperationException.
        if (cancellationToken.IsCancellationRequested)
        {
            if (reader.BaseStream is null)
                throw new ObjectDisposedException(reader.GetType().Name, "Cannot read from a closed TextReader.");

            return new ValueTask<int>(Task.FromCanceled<int>(cancellationToken));
        }

        if (MemoryMarshal.TryGetArray<char>(buffer, out var segment))
            return new ValueTask<int>(reader.ReadAsync(segment.Array!, segment.Offset, segment.Count).WaitAsync(cancellationToken));

        return FinishReadAsync(reader, buffer, cancellationToken);

        static async ValueTask<int> FinishReadAsync(StreamReader reader, Memory<char> destination, CancellationToken cancellationToken)
        {
            var local = new char[destination.Length];
            var result = await reader.ReadAsync(local, 0, local.Length).WaitAsync(cancellationToken).ConfigureAwait(false);
            new ReadOnlySpan<char>(local, 0, result).CopyTo(destination.Span);
            return result;
        }
    }

    internal static ValueTask<int> ReadAsync(this Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (MemoryMarshal.TryGetArray<byte>(buffer, out var segment))
            return new ValueTask<int>(stream.ReadAsync(segment.Array!, segment.Offset, segment.Count, cancellationToken).WaitAsync(cancellationToken));

        return FinishReadAsync(stream, buffer, cancellationToken);

        static async ValueTask<int> FinishReadAsync(Stream stream, Memory<byte> destination, CancellationToken cancellationToken)
        {
            var local = new byte[destination.Length];
            var result = await stream.ReadAsync(local, 0, local.Length, cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
            new ReadOnlySpan<byte>(local, 0, result).CopyTo(destination.Span);
            return result;
        }
    }

    // A download's writes to the caller's destination: the stream's own array overload, without WaitAsync, so a write is never abandoned.
    internal static ValueTask WriteAsync(this Stream stream, ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken)
    {
        if (MemoryMarshal.TryGetArray(buffer, out var segment))
            return new ValueTask(stream.WriteAsync(segment.Array!, segment.Offset, segment.Count, cancellationToken));

        var sharedBuffer = ArrayPool<byte>.Shared.Rent(buffer.Length);
        buffer.Span.CopyTo(sharedBuffer);
        return new ValueTask(FinishWriteAsync(stream.WriteAsync(sharedBuffer, 0, buffer.Length, cancellationToken), sharedBuffer));

        static async Task FinishWriteAsync(Task writeTask, byte[] localBuffer)
        {
            try
            {
                await writeTask.ConfigureAwait(false);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(localBuffer);
            }
        }
    }

    // Task<TResult>.WaitAsync(CancellationToken): .NET's WaitAsync(uint, TimeProvider, CancellationToken) with an infinite timeout
    // (src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/Task_T.cs), so no timer.
    internal static Task<T> WaitAsync<T>(this Task<T> task, CancellationToken cancellationToken)
    {
        if (task.IsCompleted || !cancellationToken.CanBeCanceled)
            return task;

        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<T>(cancellationToken);

        return new CancellationPromise<T>(task, cancellationToken).Task;
    }

    /// <summary>
    /// .NET's <c>Task.CancellationPromise&lt;TResult&gt;</c> (src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/Task.cs)
    /// without the timer, on public APIs: a <see cref="TaskCompletionSource{TResult}"/> in place of the promise task, a
    /// <c>ContinueWith</c> in place of the internal completion action, and <see cref="CancellationToken.Register(Action{object?}, object?)"/>
    /// in place of <c>UnsafeRegister</c>, which netstandard2.0 lacks.
    /// </summary>
    /// <remarks>
    /// One difference on purpose: when the token wins, .NET removes its completion action from the source task (the internal
    /// <c>RemoveContinuation</c>), so a later fault of the abandoned task goes unobserved. Here the continuation stays and reads the fault
    /// (<see cref="Task.Exception"/> marks it observed), because an abandoned .NET Framework body read faults once its response is
    /// disposed, and that must not reach <see cref="TaskScheduler.UnobservedTaskException"/> (http.md). It costs nothing extra: it is the
    /// continuation that completes the promise. A cancelled source passes on its token through the exception it throws, as .NET passes on
    /// the source's cancellation; the exception itself is a new one.
    /// </remarks>
    private sealed class CancellationPromise<TResult> : TaskCompletionSource<TResult>
    {
        private readonly CancellationToken _token;
        private readonly CancellationTokenRegistration _registration;

        internal CancellationPromise(Task<TResult> source, CancellationToken token)
        {
            _token = token;

            // Register with the target task.
            _ = source.ContinueWith(static (completingTask, state) => ((CancellationPromise<TResult>)state!).Invoke(completingTask), this,
                CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

            // Register with the cancellation token.
            _registration = token.Register(static state =>
            {
                var thisRef = (CancellationPromise<TResult>)state!;
                thisRef.TrySetCanceled(thisRef._token);
            }, this);

            // If the task completed before the registration, the continuation found no registration to dispose: dispose it here.
            // Unregistration is idempotent and thread-safe.
            if (Task.IsCompleted)
                _registration.Dispose();
        }

        private void Invoke(Task<TResult> completingTask)
        {
            bool set;
            switch (completingTask.Status)
            {
                case TaskStatus.Canceled:
                    set = TrySetCanceled(GetCancellationToken(completingTask));
                    break;
                case TaskStatus.Faulted:
                    // Reading Exception observes the fault even when the token already completed the promise.
                    set = TrySetException(completingTask.Exception!.InnerExceptions);
                    break;
                default:
                    set = TrySetResult(completingTask.Result);
                    break;
            }

            if (set)
                _registration.Dispose();
        }

        // The token of a canceled task, which Task keeps internal: TaskCanceledException's constructor reads it, without a throw.
        private static CancellationToken GetCancellationToken(Task<TResult> canceledTask)
            => new TaskCanceledException(canceledTask).CancellationToken;
    }

    // The values of dotnet/runtime (src/libraries/System.Net.Primitives/src/System/Net/
    // HttpStatusCode.cs: TooManyRequests = 429; src/libraries/System.Net.Mail/src/System/Net/Mime/MediaTypeNames.cs: Json). .NET declares
    // an enum member and a const; an extension block can declare neither, so these are static properties with the same values.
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
        internal static string Concat(ReadOnlySpan<char> str0, ReadOnlySpan<char> str1)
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
}
#endif

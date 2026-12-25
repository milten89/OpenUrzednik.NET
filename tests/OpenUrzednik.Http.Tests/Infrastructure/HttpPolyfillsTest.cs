// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// No dotnet/runtime tests: the shared helpers of this class's test files; each test file names the runtime tests it ports.
using System.Net;

#if NET
using System.Net.Mime;
#else
using OpenUrzednik.Http.Infrastructure;
#endif

namespace OpenUrzednik.Http.Tests.Infrastructure;

// src/Http/Polyfills/HttpPolyfills.cs. Without NET (net472 here, every target in OpenUrzednik.Http.NetStandardBranch.Tests) the helpers
// call the polyfills by name, so they run even where .NET has the member; with NET they call .NET's members, so the same tests pin
// the polyfills to .NET's behaviour. TestCommon has stream polyfills of its own for .NET Framework, another reason to name them.
public partial class HttpPolyfillsTest
{
#if NET
    private static ValueTask<int> ReadAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken) => stream.ReadAsync(buffer, cancellationToken);

    private static ValueTask<int> ReadAsync(StreamReader reader, Memory<char> buffer, CancellationToken cancellationToken) => reader.ReadAsync(buffer, cancellationToken);

    private static ValueTask WriteAsync(Stream stream, ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken) => stream.WriteAsync(buffer, cancellationToken);

    private static Task<T> WaitAsync<T>(Task<T> task, CancellationToken cancellationToken) => task.WaitAsync(cancellationToken);

    private static Task<Stream> ReadAsStreamAsync(HttpContent content, CancellationToken cancellationToken) => content.ReadAsStreamAsync(cancellationToken);

    private static string Concat(ReadOnlySpan<char> str0, ReadOnlySpan<char> str1) => string.Concat(str0, str1);

    private static HttpStatusCode TooManyRequests => HttpStatusCode.TooManyRequests;

    private static string Json => MediaTypeNames.Application.Json;
#else
    private static ValueTask<int> ReadAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken) => HttpPolyfills.ReadAsync(stream, buffer, cancellationToken);

    private static ValueTask<int> ReadAsync(StreamReader reader, Memory<char> buffer, CancellationToken cancellationToken) => HttpPolyfills.ReadAsync(reader, buffer, cancellationToken);

    private static ValueTask WriteAsync(Stream stream, ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken) => HttpPolyfills.WriteAsync(stream, buffer, cancellationToken);

    private static Task<T> WaitAsync<T>(Task<T> task, CancellationToken cancellationToken) => HttpPolyfills.WaitAsync(task, cancellationToken);

    private static Task<Stream> ReadAsStreamAsync(HttpContent content, CancellationToken cancellationToken) => HttpPolyfills.ReadAsStreamAsync(content, cancellationToken);

    private static string Concat(ReadOnlySpan<char> str0, ReadOnlySpan<char> str1) => HttpPolyfills.Concat(str0, str1);

    // C# 14 compiles a static extension property into a get_ method of its class, the name to call it by.
    private static HttpStatusCode TooManyRequests => HttpPolyfills.get_TooManyRequests();

    private static string Json => HttpPolyfills.get_Json();
#endif
}

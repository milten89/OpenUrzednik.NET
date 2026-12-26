// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// No dotnet/runtime tests: the shared helpers of this class's test files; each test file names the runtime tests it ports.
namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Polyfills;

// src/OpenUrzednik.MF.WhiteList.FlatFile/Polyfills/StreamPolyfills.cs on net472, .NET's members on .NET. TestCommon has stream
// polyfills of its own for .NET Framework, so on net472 the helpers name the package's.
public partial class StreamPolyfillsTest
{
#if NET
    private static ValueTask<int> ReadAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken) => stream.ReadAsync(buffer, cancellationToken);

    private static ValueTask WriteAsync(Stream stream, ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken) => stream.WriteAsync(buffer, cancellationToken);

    private static ValueTask ReadExactlyAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken) => stream.ReadExactlyAsync(buffer, cancellationToken);
#else
    private static ValueTask<int> ReadAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken) => FlatFile.StreamPolyfills.ReadAsync(stream, buffer, cancellationToken);

    private static ValueTask WriteAsync(Stream stream, ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken) => FlatFile.StreamPolyfills.WriteAsync(stream, buffer, cancellationToken);

    private static ValueTask ReadExactlyAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken) => FlatFile.StreamPolyfills.ReadExactlyAsync(stream, buffer, cancellationToken);
#endif
}

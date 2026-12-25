// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Ported from dotnet/runtime at ba7e71b3cf9c1489c4fe0d96563e12be3312be7e (src/libraries/Common/tests/System/IO/DelegateStream.cs):
// the members .NET's stream tests use, for the tests of the stream polyfills.
namespace OpenUrzednik.TestCommon;

/// <summary>A stream whose members run the delegates it is given, as .NET's tests of <see cref="Stream"/> use it.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1844:Provide memory-based overrides of async methods when subclassing 'Stream'", Justification = "The tests check that the memory-based methods (the base Stream's, or the polyfills') reach these array-based ones.")]
public sealed class DelegateStream : Stream
{
    private readonly Func<bool> _canReadFunc;
    private readonly Func<bool> _canWriteFunc;
    private readonly Func<byte[], int, int, int> _readFunc;
    private readonly Func<byte[], int, int, CancellationToken, Task<int>> _readAsyncFunc;
    private readonly Action<byte[], int, int> _writeFunc;
    private readonly Func<byte[], int, int, CancellationToken, Task> _writeAsyncFunc;

    public DelegateStream(
        Func<bool>? canReadFunc = null,
        Func<bool>? canWriteFunc = null,
        Func<byte[], int, int, int>? readFunc = null,
        Func<byte[], int, int, CancellationToken, Task<int>>? readAsyncFunc = null,
        Action<byte[], int, int>? writeFunc = null,
        Func<byte[], int, int, CancellationToken, Task>? writeAsyncFunc = null)
    {
        _canReadFunc = canReadFunc ?? (() => false);
        _canWriteFunc = canWriteFunc ?? (() => false);
        _readFunc = readFunc ?? ((_, _, _) => throw new NotSupportedException());
        _readAsyncFunc = readAsyncFunc ?? ((buffer, offset, count, cancellationToken) =>
            cancellationToken.IsCancellationRequested ? Task.FromCanceled<int>(cancellationToken) : Task.FromResult(_readFunc(buffer, offset, count)));
        _writeFunc = writeFunc ?? ((_, _, _) => throw new NotSupportedException());
        _writeAsyncFunc = writeAsyncFunc ?? ((buffer, offset, count, cancellationToken) =>
        {
            if (cancellationToken.IsCancellationRequested)
                return Task.FromCanceled(cancellationToken);

            _writeFunc(buffer, offset, count);
            return Task.CompletedTask;
        });
    }

    public override bool CanRead => _canReadFunc();

    public override bool CanSeek => false;

    public override bool CanWrite => _canWriteFunc();

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => _readFunc(buffer, offset, count);

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => _readAsyncFunc(buffer, offset, count, cancellationToken);

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => _writeFunc(buffer, offset, count);

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => _writeAsyncFunc(buffer, offset, count, cancellationToken);
}

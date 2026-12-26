// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Ported from dotnet/runtime at ba7e71b3cf9c1489c4fe0d96563e12be3312be7e (src/libraries/Common/tests/System/IO/PositionValueStream.cs):
// a read-only stream of totalCount bytes whose values count up from 0, read in chunks of half the rest. Unchanged but for the
// namespace, the class modifiers, the analyzers' style and a sealed Dispose override.
namespace OpenUrzednik.Benchmarks.Tests;

internal class PositionValueStream(int totalCount) : Stream
{
    private int _remaining = totalCount;
    private byte _written;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Style", "CA1513:Use ObjectDisposedException throw helper", Justification = "The original's exception; this project has no ObjectDisposedException.ThrowIf on net472.")]
    public override int Read(byte[] buffer, int offset, int count)
    {
        if (_remaining < 0)
            throw new ObjectDisposedException(nameof(PositionValueStream));

        if (_remaining == 0)
            return 0;

        var localLimit = _remaining / 2;

        if (localLimit == 0)
            localLimit = _remaining;

        if (localLimit > count)
            localLimit = count;

        for (var i = 0; i < localLimit; i++)
        {
            buffer[offset + i] = _written;

            unchecked
            {
                _written++;
            }
        }

        _remaining -= localLimit;
        return localLimit;
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        _remaining = -1;
        base.Dispose(disposing);
    }
}

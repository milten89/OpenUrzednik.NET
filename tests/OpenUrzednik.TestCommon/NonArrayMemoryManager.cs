using System.Buffers;

namespace OpenUrzednik.TestCommon;

/// <summary>
/// Memory that <see cref="System.Runtime.InteropServices.MemoryMarshal.TryGetArray{T}"/> can't see as an array, the case .NET's
/// stream tests cover with native memory (NativeMemoryManager): the polyfills then take their pooled-buffer path. Managed, so the tests
/// need no unsafe code; it can't be pinned.
/// </summary>
public sealed class NonArrayMemoryManager<T> : MemoryManager<T>
{
    private readonly T[] _items;

    public NonArrayMemoryManager(int length) => _items = new T[length];

    public override Span<T> GetSpan() => _items;

    public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();

    public override void Unpin() => throw new NotSupportedException();

    [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP010:Call base.Dispose(disposing)", Justification = "MemoryManager<T>.Dispose(bool) is abstract: there's no base to call, and the array needs no release.")]
    protected override void Dispose(bool disposing)
    {
    }
}

namespace OpenUrzednik.MF.WhiteList.FlatFile.Common;

/// <summary>
/// Disposes an object when its <c>using</c> scope ends, unless <see cref="Release"/> handed the object on first: the <c>using</c> form of
/// "dispose it on failure, keep it on success".
/// </summary>
/// <typeparam name="T">The guarded object's type.</typeparam>
internal sealed class DisposeGuard<T> : IDisposable
    where T : class, IDisposable
{
    private T? _value;

    /// <param name="value">The object to guard (or <see langword="null"/>: nothing to guard); the guard owns it until <see cref="Release"/>.</param>
    internal DisposeGuard(T? value) => _value = value;

    /// <summary>Whether the guard holds an object: <see langword="false"/> after <see cref="Release"/>, <see cref="Dispose"/>, or for <see langword="null"/>.</summary>
    internal bool HasValue => _value is not null;

    /// <summary>The guarded object.</summary>
    /// <exception cref="InvalidOperationException"><see cref="Release"/> handed it on.</exception>
    internal T Value => _value ?? throw new InvalidOperationException("The object was handed on.");

    /// <summary>Hands the object on: disposing the guard no longer disposes it.</summary>
    internal void Release() => _value = null;

    /// <summary>Disposes the object once, unless <see cref="Release"/> handed it on.</summary>
    public void Dispose()
    {
        var value = _value;
        _value = null;
        value?.Dispose();
    }
}

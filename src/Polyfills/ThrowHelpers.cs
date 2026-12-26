// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/ArgumentNullException.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/ArgumentException.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/ObjectDisposedException.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/ArgumentOutOfRangeException.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/ThrowHelper.cs
// Ported from dotnet/runtime (src/libraries/System.Private.CoreLib/src/System/
// ArgumentNullException.cs, ArgumentException.cs, ObjectDisposedException.cs, ArgumentOutOfRangeException.cs and ThrowHelper.cs),
// with the messages of its Strings.resx, formatted as its SR.Format formats them (string.Format in the current culture).
// ArgumentOutOfRangeException.ThrowIfNegative is generic over INumberBase<T> on .NET, which netstandard2.0 lacks: here it takes an
// int, the type the code passes. netstandard2.0 only (src/Directory.Build.props): the guard methods .NET has as static members, added
// as C# 14 static extension members so the call sites are the same on every target (ADR-0005). tests/OpenUrzednik.Http.Tests/Polyfills
// runs .NET's own tests of these members on them (net472) and on the BCL (.NET).

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace System;

internal static class ArgumentNullExceptionPolyfill
{
    extension(ArgumentNullException)
    {
        public static void ThrowIfNull([NotNull] object? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null)
        {
            if (argument is null)
                Throw(paramName);
        }
    }

    [DoesNotReturn]
    private static void Throw(string? paramName) => throw new ArgumentNullException(paramName);
}

internal static class ArgumentExceptionPolyfill
{
    extension(ArgumentException)
    {
        public static void ThrowIfNullOrEmpty([NotNull] string? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null)
        {
            // string.IsNullOrEmpty(argument), spelled out: netstandard2.0's string has no nullable annotations.
            if (argument is null || argument.Length == 0)
                ThrowNullOrEmptyException(argument, paramName);
        }

        public static void ThrowIfNullOrWhiteSpace([NotNull] string? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null)
        {
            // string.IsNullOrWhiteSpace(argument), with the null check spelled out for the same reason.
            if (argument is null || string.IsNullOrWhiteSpace(argument))
                ThrowNullOrWhiteSpaceException(argument, paramName);
        }
    }

    [DoesNotReturn]
    private static void ThrowNullOrEmptyException(string? argument, string? paramName)
    {
        ArgumentNullException.ThrowIfNull(argument, paramName);
        throw new ArgumentException("The value cannot be an empty string.", paramName);
    }

    [DoesNotReturn]
    private static void ThrowNullOrWhiteSpaceException(string? argument, string? paramName)
    {
        ArgumentNullException.ThrowIfNull(argument, paramName);
        throw new ArgumentException("The value cannot be an empty string or composed entirely of whitespace.", paramName);
    }
}

internal static class ObjectDisposedExceptionPolyfill
{
    extension(ObjectDisposedException)
    {
        public static void ThrowIf([DoesNotReturnIf(true)] bool condition, object instance)
        {
            if (condition)
                ThrowObjectDisposedException(instance);
        }

        public static void ThrowIf([DoesNotReturnIf(true)] bool condition, Type type)
        {
            if (condition)
                ThrowObjectDisposedException(type);
        }
    }

    [DoesNotReturn]
    private static void ThrowObjectDisposedException(object? instance) => throw new ObjectDisposedException(instance?.GetType().FullName);

    [DoesNotReturn]
    private static void ThrowObjectDisposedException(Type? type) => throw new ObjectDisposedException(type?.FullName);
}

internal static class ArgumentOutOfRangeExceptionPolyfill
{
    extension(ArgumentOutOfRangeException)
    {
        public static void ThrowIfNegative(int value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
        {
            if (value < 0)
                ThrowNegative(value, paramName);
        }

        public static void ThrowIfGreaterThan<T>(T value, T other, [CallerArgumentExpression(nameof(value))] string? paramName = null)
            where T : IComparable<T>
        {
            if (value.CompareTo(other) > 0)
                ThrowGreater(value, other, paramName);
        }
    }

    [DoesNotReturn]
    private static void ThrowNegative<T>(T value, string? paramName)
        => throw new ArgumentOutOfRangeException(paramName, value, string.Format(CultureInfo.CurrentCulture, "{0} ('{1}') must be a non-negative value.", paramName, value));

    [DoesNotReturn]
    private static void ThrowGreater<T>(T value, T other, string? paramName)
        => throw new ArgumentOutOfRangeException(paramName, value, string.Format(CultureInfo.CurrentCulture, "{0} ('{1}') must be less than or equal to '{2}'.", paramName, value, other));
}

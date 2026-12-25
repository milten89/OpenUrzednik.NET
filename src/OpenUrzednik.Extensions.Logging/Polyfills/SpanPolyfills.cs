// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/Text/StringBuilder.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/String.Manipulation.cs
// Ported from dotnet/runtime: StringBuilder.Append(ReadOnlySpan<char>)
// (src/libraries/System.Private.CoreLib/src/System/Text/StringBuilder.cs, Append and AppendWithExpansion: the same MaxCapacity check
// and exception, then the characters one by one, because netstandard2.0's only span-free bulk append, Append(char*, int), needs
// unsafe code, which this package doesn't allow) and string.Concat(ReadOnlySpan<char>, ReadOnlySpan<char>, ReadOnlySpan<char>)
// (String.Manipulation.cs, with a char array in place of FastAllocateString). tests/OpenUrzednik.Extensions.Logging.Tests/Polyfills
// runs .NET's tests of both on them.
#if !NET
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace OpenUrzednik.Extensions.Logging;

/// <summary>
/// The span overloads netstandard2.0 lacks, with the .NET names, so <see cref="LogValues"/> keeps its allocation-free .NET code.
/// </summary>
internal static class SpanPolyfills
{
    [SuppressMessage("Usage", "CA2208:Instantiate argument exceptions correctly", Justification = "The BCL's exception: .NET's StringBuilder names the length of the appended characters valueCount.")]
    internal static StringBuilder Append(this StringBuilder builder, ReadOnlySpan<char> value)
    {
        if (value.Length != 0)
        {
            var newLength = builder.Length + value.Length;
            if (newLength > builder.MaxCapacity || newLength < value.Length)
                throw new ArgumentOutOfRangeException("valueCount", "The length cannot be greater than the capacity.");

            builder.EnsureCapacity(newLength);
            foreach (var c in value)
                builder.Append(c);
        }

        return builder;
    }

    extension(string)
    {
        internal static string Concat(ReadOnlySpan<char> str0, ReadOnlySpan<char> str1, ReadOnlySpan<char> str2)
        {
            var length = checked(str0.Length + str1.Length + str2.Length);
            if (length == 0)
                return string.Empty;

            var result = new char[length];
            str0.CopyTo(result);
            str1.CopyTo(result.AsSpan(str0.Length));
            str2.CopyTo(result.AsSpan(str0.Length + str1.Length));
            return new string(result);
        }
    }
}
#endif

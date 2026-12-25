// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/Diagnostics/CodeAnalysis/ConstantExpectedAttribute.cs
// Ported from dotnet/runtime, internal instead of public (each assembly keeps its own copy). An attribute without behaviour: it has no
// tests of its own.
#if !NET
namespace System.Diagnostics.CodeAnalysis;

/// <summary>
/// .NET 7's analyzer hint, for .NET Framework, so the lane operations of #464 declare their constant shifts on every target.
/// Indicates that the specified method parameter expects a constant.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter, Inherited = false)]
internal sealed class ConstantExpectedAttribute : Attribute
{
    /// <summary>
    /// Indicates the minimum bound of the expected constant, inclusive.
    /// </summary>
    public object? Min { get; set; }

    /// <summary>
    /// Indicates the maximum bound of the expected constant, inclusive.
    /// </summary>
    public object? Max { get; set; }
}
#endif

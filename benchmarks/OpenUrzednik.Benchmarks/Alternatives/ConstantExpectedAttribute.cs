#if !NET
namespace System.Diagnostics.CodeAnalysis;

/// <summary>.NET 7's analyzer hint, for .NET Framework, so the lane operations of #464 declare their constant shifts on every target.</summary>
[AttributeUsage(AttributeTargets.Parameter)]
internal sealed class ConstantExpectedAttribute : Attribute
{
    public object? Min { get; set; }

    public object? Max { get; set; }
}
#endif

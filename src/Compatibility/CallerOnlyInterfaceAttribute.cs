namespace OpenUrzednik;

/// <summary>
/// Marks a public interface that apps only call or mock and never implement, such as a client interface: a minor version may add
/// members to it (ADR-0029). <c>package_guard.py</c> accepts a CP0006 suppression only for a member of an interface marked in its
/// source, and an architecture test checks the marks. Never put it on an interface apps are meant to implement.
/// </summary>
[AttributeUsage(AttributeTargets.Interface)]
internal sealed class CallerOnlyInterfaceAttribute : Attribute;

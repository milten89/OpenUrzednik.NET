namespace OpenUrzednik.Architecture.Tests;

/// <summary>The match timeout of every regular expression the architecture tests run (a slow pattern fails the test instead of hanging it).</summary>
internal static class RegexTimeouts
{
    public static readonly TimeSpan Default = TimeSpan.FromSeconds(1);
}

#if !NET
using System.Net;
using System.Net.Mime;

// In namespace OpenUrzednik, as the linked Path.Join polyfill: C# looks up extensions from the innermost namespace outwards, so for
// the tests (all in OpenUrzednik.* namespaces) this copy wins over the src/Http one a test sees through InternalsVisibleTo
// (OpenUrzednik.Http.Infrastructure, imported by a using) instead of clashing with it (CS0121).
namespace OpenUrzednik;

/// <summary>Members .NET has and .NET Framework doesn't; the tests use the .NET names on every target.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "C# 14 compiles each extension block into a nested marker type of this class; CA1034 reports that generated type, not a nested type the code declares.")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1708:Identifiers should differ by more than case", Justification = "The names CA1708 compares are the compiler's: the marker types of the two extension blocks and their generated members; the code declares no two names that differ only by case.")]
public static class TestPolyfills
{
    extension(HttpStatusCode)
    {
        public static HttpStatusCode TooManyRequests => (HttpStatusCode)429;

        public static HttpStatusCode UnprocessableEntity => (HttpStatusCode)422;
    }

    extension(MediaTypeNames.Application)
    {
        public static string Json => "application/json";
    }
}
#endif

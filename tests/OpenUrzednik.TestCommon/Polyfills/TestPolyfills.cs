// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Net.Primitives/src/System/Net/HttpStatusCode.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Net.Mail/src/System/Net/Mime/MediaTypeNames.cs
// The values of dotnet/runtime: HttpStatusCode.TooManyRequests = 429 and
// UnprocessableEntity = 422 (src/libraries/System.Net.Primitives/src/System/Net/HttpStatusCode.cs), MediaTypeNames.Application.Json =
// "application/json" (src/libraries/System.Net.Mail/src/System/Net/Mime/MediaTypeNames.cs). tests/OpenUrzednik.Core.Tests/Polyfills
// pins them on net472 and on the BCL (.NET).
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

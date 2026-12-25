// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// No dotnet/runtime tests: the shared helpers of this class's test files; each test file names the runtime tests it ports.
namespace OpenUrzednik.Http.Tests.Polyfills;

// The string polyfills of src/Polyfills/BclPolyfills.cs (through OpenUrzednik.Http.TestHost on net472). TestCommon has an EndsWith(char)
// of its own for .NET Framework, so on net472 the tests name the one they test; on .NET they call the BCL's member.
public partial class StringPolyfillTest
{
    private static bool EndsWith(string value, char c)
#if NET
        => value.EndsWith(c);
#else
        => StringPolyfill.EndsWith(value, c);
#endif
}

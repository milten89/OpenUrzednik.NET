// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/Common/tests/System/EnumTypes.cs
namespace OpenUrzednik.Benchmarks.Tests;

// The benchmarks' polyfills for .NET Framework (benchmarks/OpenUrzednik.Benchmarks/Polyfills/FrameworkPolyfills.cs), which this project
// links: the benchmarks have no test project. In namespace OpenUrzednik.Benchmarks.Tests, so C# finds the linked members before
// TestCommon's polyfills of the same names (extension lookup goes from the innermost namespace outwards); on .NET the tests run the
// BCL's members. The file tests work in a directory of their own under the temp folder.
public sealed partial class FrameworkPolyfillsTest : IDisposable
{
    private readonly string _directory = Path.Join(Path.GetTempPath(), "oun-benchmark-polyfills-" + Guid.NewGuid().ToString("N"));

    public FrameworkPolyfillsTest() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // A file a test left open on Windows; the temp folder's own clean-up removes it.
        }
    }

    private string GetTestFilePath() => Path.Join(_directory, Guid.NewGuid().ToString("N"));

    // The arrange and assert steps use the synchronous File methods, not the members under test.
    private static void CreateEmptyFile(string path) => File.Create(path).Dispose();

    private static void WriteBytes(string path, byte[] bytes) => File.WriteAllBytes(path, bytes);

    private static byte[] ReadBytes(string path) => File.ReadAllBytes(path);

    private static string ReadText(string path) => File.ReadAllText(path);

    private static void WriteText(string path, string text) => File.WriteAllText(path, text);

    // .NET's test enums (dotnet/runtime, src/libraries/Common/tests/System/EnumTypes.cs), with
    // their names, values and underlying types.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1008:Enums should have zero value", Justification = ".NET's test enums, as EnumTypes.cs declares them.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1028:Enum Storage should be Int32", Justification = "One enum per underlying type is what the tests cover.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = ".NET's test enums, as EnumTypes.cs names them.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = ".NET's test enums, as EnumTypes.cs names them.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1069:Enums values should not be duplicated", Justification = "SimpleEnum's duplicates are part of what .NET's tests cover.")]
    private static class TestEnums
    {
        internal enum SimpleEnum { Red = 1, Blue = 2, Green = 3, Green_a = 3, Green_b = 3, B = 4 }

        internal enum ByteEnum : byte { Min = byte.MinValue, One = 1, Two = 2, Max = byte.MaxValue }

        internal enum SByteEnum : sbyte { Min = sbyte.MinValue, One = 1, Two = 2, Max = sbyte.MaxValue }

        internal enum Int32Enum : int { Min = int.MinValue, One = 1, Two = 2, Max = int.MaxValue }

        internal enum UInt64Enum : ulong { Min = ulong.MinValue, One = 1, Two = 2, Max = ulong.MaxValue }
    }
}

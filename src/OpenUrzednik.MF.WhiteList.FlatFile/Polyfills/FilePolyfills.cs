// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/IO/File.cs
// Ported from dotnet/runtime (src/libraries/System.Private.CoreLib/src/System/IO/File.cs:
// File.Move(string, string, bool), its argument checks and its FileNotFoundException). .NET then moves with FileSystem.MoveFile
// (MoveFileEx with MOVEFILE_REPLACE_EXISTING on Windows, rename on Unix), which netstandard2.0 lacks: an existing destination is
// replaced with File.Replace instead, the one replacing move netstandard2.0 has (both files are in the store's directory, on one
// volume). tests/OpenUrzednik.MF.WhiteList.FlatFile.Tests/Polyfills/FilePolyfillsTest.Move.cs runs .NET's tests of the member on it.
#if !NET
using System.Globalization;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// <c>File.Move(string, string, bool overwrite)</c> came in .NET Core 3.0: this member gives netstandard2.0 the same signature, so the
/// disk store's call site needs no <c>#if</c>. It runs once per import.
/// </summary>
internal static class FilePolyfills
{
    extension(File)
    {
        internal static void Move(string sourceFileName, string destFileName, bool overwrite)
        {
            ArgumentException.ThrowIfNullOrEmpty(sourceFileName);
            ArgumentException.ThrowIfNullOrEmpty(destFileName);

            var fullSourceFileName = Path.GetFullPath(sourceFileName);
            var fullDestFileName = Path.GetFullPath(destFileName);

            if (!File.Exists(fullSourceFileName))
                throw new FileNotFoundException(string.Format(CultureInfo.CurrentCulture, "Could not find file '{0}'.", fullSourceFileName), fullSourceFileName);

            if (overwrite && File.Exists(fullDestFileName))
                File.Replace(fullSourceFileName, fullDestFileName, null);
            else
                File.Move(fullSourceFileName, fullDestFileName);
        }
    }
}
#endif

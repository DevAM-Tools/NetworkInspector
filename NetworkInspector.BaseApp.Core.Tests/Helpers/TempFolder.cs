// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Helpers;

/// <summary>A unique folder under the temporary path, deleted on dispose. Not thread-safe; one per test.</summary>
internal sealed class TempFolder : IDisposable
{
    /// <summary>Creates the folder.</summary>
    internal TempFolder() => Path = TestRunTemp.CreateFolder("ni-baseapp-").FullName;

    /// <summary>The fully qualified folder path.</summary>
    internal string Path { get; }

    /// <summary>A path below the folder.</summary>
    /// <param name="name">The relative name.</param>
    /// <returns>The full path.</returns>
    internal string Combine(string name) => System.IO.Path.Combine(Path, name);

    /// <inheritdoc/>
    public void Dispose()
    {
        // A file a test still holds open keeps the folder; the system cleans the temporary folder later.
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(exception.Message);
        }
    }
}

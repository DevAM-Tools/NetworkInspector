// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Helpers;

/// <summary>Paths of the repository the tests run in. Thread-safe (computed once).</summary>
internal static class RepositoryPaths
{
    /// <summary>The folder that holds <c>NetworkInspector.slnx</c>, found by walking up from the test
    /// binaries.</summary>
    internal static string Root { get; } = _FindRoot();

    /// <summary>Walks up from <see cref="AppContext.BaseDirectory"/>.</summary>
    /// <returns>The repository root.</returns>
    /// <exception cref="InvalidOperationException">No parent holds the solution file.</exception>
    private static string _FindRoot()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "NetworkInspector.slnx")))
        {
            folder = folder.Parent;
        }

        return folder is null
            ? throw new InvalidOperationException("NetworkInspector.slnx was not found above the test binaries.")
            : folder.FullName;
    }
}

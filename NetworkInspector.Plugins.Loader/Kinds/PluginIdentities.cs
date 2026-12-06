// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>Display identities of rows the scan could not identify. Stateless; thread-safe.</summary>
internal static class PluginIdentities
{
    /// <summary>
    /// The identity of a row without a plugin identity (a missing path, a directly named file that is no plugin
    /// assembly):
    /// the last path segment as name and UI name, empty version, description, and entry type, no kinds, not built in.
    /// </summary>
    /// <param name="path">The configured or found path.</param>
    /// <returns>The display identity; shown, never used as a key.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    internal static PluginIdentity ForPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        // The last segment of a path that ends with a separator is empty: then the whole path is the name.
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        if (name.Length == 0)
        {
            name = path;
        }

        return new PluginIdentity(name, name, string.Empty, string.Empty, string.Empty, [], path, string.Empty,
            BuiltIn: false);
    }
}

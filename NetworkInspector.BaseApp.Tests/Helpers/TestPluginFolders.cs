// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>The plugin folders the build copies next to the tests (<c>TestPlugins/&lt;name&gt;</c>) and the
/// <c>--set</c> text that
/// points <c>plugins.paths</c> at them.</summary>
/// <remarks>Stateless; thread-safe.</remarks>
internal static class TestPluginFolders
{
    /// <summary>The full path of one copied plugin folder.</summary>
    /// <param name="name">The folder name, for example <c>AgentTestPlugin</c>.</param>
    /// <returns>The path.</returns>
    public static string Of(string name) => Path.Combine(AppContext.BaseDirectory, "TestPlugins", name);

    /// <summary>Copies a plugin folder to a new place, so a test can move a plugin between starts.</summary>
    /// <param name="name">The folder name.</param>
    /// <param name="target">The new folder.</param>
    /// <returns><paramref name="target"/>.</returns>
    public static string CopyTo(string name, string target)
    {
        _ = Directory.CreateDirectory(target);
        foreach (string file in Directory.EnumerateFiles(Of(name)))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }

        return target;
    }

    /// <summary>The <c>key=value</c> text of <c>--set plugins.paths</c> for folders given as full paths.</summary>
    /// <param name="folders">The folders.</param>
    /// <returns>The text, the value as a JSON array.</returns>
    public static string PathsOverride(params string[] folders) => "plugins.paths=" + JsonSerializer.Serialize(folders);
}

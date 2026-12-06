// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests.TestPlugins;

/// <summary>
/// A plugin whose type initializer writes <c>static-ctor-ran.txt</c> next to its own assembly file, so a test can prove
/// that scanning the file ran no plugin code. It states a host requirement, so the same scan proves that the
/// requirement
/// is read from metadata too. Healthy otherwise; contributes nothing.
/// </summary>
[PluginEntry("test.staticmarker", "Static marker", "Writes a marker file when its type initializer runs.")]
[PluginRequiresHost("1.0.0")]
public sealed class StaticCtorMarkerPlugin : IPlugin
{
    /// <summary>Written by the type initializer: the marker proves that plugin code ran.</summary>
    private static readonly string _Marker = _WriteMarker();

    /// <summary>Creates the plugin; reading the static field runs the type initializer.</summary>
    public StaticCtorMarkerPlugin()
    {
        _ = _Marker;
    }

    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
    }

    /// <summary>Writes the marker file next to the assembly.</summary>
    /// <returns>The marker path.</returns>
    private static string _WriteMarker()
    {
        string path = Path.Combine(Path.GetDirectoryName(typeof(StaticCtorMarkerPlugin).Assembly.Location) ?? ".", "static-ctor-ran.txt");
        File.WriteAllText(path, "ran");
        return path;
    }
}

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins.Marker;

/// <summary>A test plugin that acts at construction: its constructor writes <c>ctor-ran.txt</c> next to its assembly,
/// so a test
/// sees whether plugin code ran before the licenses were accepted. It adds the page <c>marker</c> and ships
/// <c>wwwroot/marker.js</c>.</summary>
[PluginEntry("testplugins.marker", "Marker Plugin", "Leaves a marker file when constructed; ships a static file.")]
public sealed class MarkerCtorPlugin : ISamplePlugin
{
    /// <summary>Writes the marker file next to the assembly.</summary>
    public MarkerCtorPlugin()
    {
        string folder = Path.GetDirectoryName(typeof(MarkerCtorPlugin).Assembly.Location) ?? AppContext.BaseDirectory;
        File.WriteAllText(Path.Combine(folder, "ctor-ran.txt"), "constructed");
    }

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddPage<MarkerPage>(new PageDeclaration("marker", LocalText.Fixed("Marker"), "file", MenuPlace.Application, 500,
            ReachableBeforeAcceptance: false, ParametersType: null, builder.Plugin.Name));
    }
}

/// <summary>A test plugin that needs a newer host than any real one: the scan skips it and its reason names the host's
/// version,
/// which proves that the scan compares the application's identity version.</summary>
[PluginEntry("testplugins.newerhost", "Newer Host Plugin", "Needs host 99.0.0 or newer; it is always skipped.")]
[PluginRequiresHost("99.0.0")]
public sealed class NewerHostPlugin : ISamplePlugin
{
    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder) => ArgumentNullException.ThrowIfNull(builder);
}

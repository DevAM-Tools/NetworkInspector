// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Plugins;

/// <summary>Plugins an application ships in a folder of its own pass the same scan rules as the plugins of
/// <c>plugins.paths</c>.</summary>
/// <remarks>The application folder <c>AppFolderRules</c> is laid out by the build of this test project (inside the
/// test's base
/// directory, the only place an application folder may be): the newer-host plugin and a license variant at its top, a
/// third plugin in
/// the subfolder <c>nested</c>. <c>plugins.paths</c> names the same license variant with a higher version.
/// Sync: the target
/// <c>_CopyApplicationFolderFixtures</c> of the test project file.</remarks>
[Category("Slow")] // Slow by design: an in-process host with a plugin scan.
public sealed class ApplicationFolderRulesTests
{
    /// <summary>The application folder the build lays out, relative to the base directory.</summary>
    private const string _Folder = "AppFolderRules";

    [Test, Property("Card", "TEST-PLUGIN-APP-FOLDER-RULES")]
    public async Task ApplicationPluginsPassTheHostTheNameAndTheFolderRule()
    {
        string newer = TestPluginFolders.Of("AppFolderNewerVariant");
        await using InProcessSample sample = await InProcessSample.StartAsync(static builder => builder.Core.PluginKinds
            .AddApplicationFolder(_Folder),
            arguments: ["--set", TestPluginFolders.PathsOverride(newer)]);

        IReadOnlyList<PluginRow> rows = sample.Composition.Plugins.Rows();
        PluginRow host = rows.Single(static row => row.Name == "testplugins.newerhost");
        PluginRow[] variants = [.. rows.Where(static row => row.Name == "test.licensevariant")];
        PluginRow shipped = variants.Single(static row => row.Origin == PluginOrigin.Application);
        PluginRow setting = variants.Single(static row => row.Origin == PluginOrigin.Setting);

        await Assert.That(host.State).IsEqualTo(PluginState.Skipped);
        await Assert.That(host.Reason).StartsWith("needs Sample Application 99.0.0 or newer, this is ");
        await Assert.That(host.Origin).IsEqualTo(PluginOrigin.Application);
        await Assert.That(setting.State).IsEqualTo(PluginState.Waiting);
        await Assert.That(setting.Version).IsEqualTo("2.0.0");
        await Assert.That(shipped.State).IsEqualTo(PluginState.Skipped);
        await Assert.That(shipped.Reason).IsEqualTo("superseded by test.licensevariant 2.0.0 at " + setting.Path);
        await Assert.That(rows.Any(static row => row.Name == "test.bystander")).IsFalse();
    }
}

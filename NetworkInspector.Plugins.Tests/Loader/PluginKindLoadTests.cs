// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>Plugins load only for the kinds the application defines, and are configured once per defined
/// kind.</summary>
[ClassDataSource<KindContracts>(Shared = SharedType.PerTestSession)]
[Category("Slow")] // Slow by design: compiles plugin assemblies (Roslyn).
internal sealed class PluginKindLoadTests(KindContracts contracts)
{
    /// <summary>The fixture (kept so the session builds the contracts before the first test).</summary>
    private readonly KindContracts _Contracts = contracts;

    /// <summary>The counter of the other contract's configure calls.</summary>
    private static int _OtherConfigured() =>
        (int)Expect.NotNull(Expect.NotNull(KindContracts.OtherAssembly.GetType("Other.Contract.OtherCalls")).GetField("Configured")).GetValue(null)!;

    [Test, Property("Card", "TEST-PLUGIN-KIND-MATCH")]
    public async Task APluginLoadsOnlyForDefinedKindsAndIsConfiguredOncePerDefinedKind()
    {
        using LoaderHarness harness = new("kind-match");
        string folder = harness.Folder.FilePath("plugins");
        string otherOnly = TestAssemblyCompiler.Compile(Path.Combine(folder, "OtherOnly.dll"), "OtherOnly", """
            namespace P
            {
                [NetworkInspector.Plugins.Abstractions.PluginEntry("Test.OtherOnly", "Other only", "")]
                public sealed class OtherOnly : Other.Contract.IOtherPlugin
                {
                    public void Configure(Other.Contract.OtherPluginBuilder builder) { Other.Contract.OtherCalls.Configured++; }
                }
            }
            """, KindContracts.ReferencePaths, informationalVersion: "1.0.0");
        _ = TestAssemblyCompiler.Compile(Path.Combine(folder, "Both.dll"), "Both", """
            namespace P
            {
                [NetworkInspector.Plugins.Abstractions.PluginEntry("Test.Both", "Both kinds", "")]
                public sealed class Both : Sample.Application.Contract.ISamplePlugin, Other.Contract.IOtherPlugin
                {
                    void NetworkInspector.Plugins.Abstractions.IPluginModule<Sample.Application.Contract.SamplePluginBuilder>.Configure(
                        Sample.Application.Contract.SamplePluginBuilder builder) { builder.Add("item"); }
                    void NetworkInspector.Plugins.Abstractions.IPluginModule<Other.Contract.OtherPluginBuilder>.Configure(
                        Other.Contract.OtherPluginBuilder builder) { Other.Contract.OtherCalls.Configured++; }
                }
            }
            """, KindContracts.ReferencePaths, informationalVersion: "1.0.0");
        int otherBefore = _OtherConfigured();

        PluginLoadReport report = await harness.LoadAsync([folder], extraKinds: [KindContracts.SampleKind()],
            applicationName: "Sample Application");

        PluginRecord skipped = report.Plugins.Single(static record => record.Identity.Name == "Test.OtherOnly");
        await Assert.That(skipped.State).IsEqualTo(PluginState.Skipped);
        await Assert.That(skipped.Reason).IsEqualTo("needs plugin kind other, which Sample Application does not define");
        await Assert.That(AppDomain.CurrentDomain.GetAssemblies().Any(assembly => !assembly.IsDynamic
            && string.Equals(assembly.Location, otherOnly, StringComparison.OrdinalIgnoreCase))).IsFalse();
        PluginRecord both = report.Plugins.Single(static record => record.Identity.Name == "Test.Both");
        await Assert.That(both.State).IsEqualTo(PluginState.Loaded);
        await Assert.That(both.Identity.Kinds).IsEquivalentTo(["sample", "other"]);
        await Assert.That(both.Contributions.Select(static entry => entry.Name)).IsEquivalentTo(["item"]);
        await Assert.That(_OtherConfigured()).IsEqualTo(otherBefore);
        await Assert.That(_Contracts).IsNotNull();
    }
}

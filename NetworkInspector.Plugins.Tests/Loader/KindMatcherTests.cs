// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// Which kinds an entry type belongs to: defined kinds only by a reference into the defining assembly, unknown kinds
/// named by
/// convention from the contract, and the skip reason for one, two, three, or no unknown kinds.
/// </summary>
internal sealed class KindMatcherTests
{
    #region Helpers

    /// <summary>A builder of a contract that no test kind defines.</summary>
    public sealed class WidgetBuilder : IPluginBuilderStage
    {
        /// <inheritdoc/>
        public void Commit()
        {
        }

        /// <inheritdoc/>
        public void Discard()
        {
        }
    }

    /// <summary>A contract that no test kind defines.</summary>
    public interface IWidgetPlugin : IPluginModule<WidgetBuilder>;

    /// <summary>A plugin of that contract.</summary>
    public sealed class WidgetPlugin : IWidgetPlugin
    {
        /// <inheritdoc/>
        public void Configure(WidgetBuilder builder)
        {
        }
    }

    /// <summary>The reference to <see cref="IPlugin"/> as a plugin file would hold it.</summary>
    private static readonly InterfaceRef _IPlugin = new("NetworkInspector.Plugins", "IPlugin", "NetworkInspector.Plugins");

    /// <summary>The reference to the non-generic module interface.</summary>
    private static readonly InterfaceRef _Module = new("NetworkInspector.Plugins.Abstractions", "IPluginModule", "NetworkInspector.Plugins.Abstractions");

    /// <summary>A matcher over the Network Inspector kind.</summary>
    private static KindMatcher _Matcher() => new([ScanHarness.NetworkInspectorKind()], "Test Application");

    /// <summary>An entry with the given interface table.</summary>
    private static ScannedEntry _Entry(IReadOnlyList<InterfaceRef> interfaces, IReadOnlyList<InterfaceRef> builders) =>
        new("P.Plugin", null, true, null, "P.Plugin", "Plugin", string.Empty, null, null, null, 20, -1, interfaces, builders);

    #endregion

    #region Metadata

    [Test]
    public async Task AKindIsDefinedByAReferenceIntoItsAssembly()
    {
        (IReadOnlyList<string> defined, IReadOnlyList<string> unknown) = _Matcher().Match(_Entry([_IPlugin, _Module],
            []));

        await Assert.That(defined).IsEquivalentTo(["networkinspector"]);
        await Assert.That(unknown).IsEmpty();
    }

    [Test]
    public async Task AnInterfaceThePluginDefinesItselfIsNeverAKind()
    {
        InterfaceRef own = new("NetworkInspector.Plugins", "IPlugin", string.Empty);
        InterfaceRef ownBuilder = new("NetworkInspector.Plugins", "IPluginBuilder", string.Empty);

        (IReadOnlyList<string> defined, IReadOnlyList<string> unknown) = _Matcher().Match(_Entry([own, _Module], [
            ownBuilder]));

        await Assert.That(defined).IsEmpty();
        await Assert.That(unknown).IsEquivalentTo(["plugin"]);
    }

    [Test]
    public async Task AnUnknownKindIsNamedFromItsInterface()
    {
        InterfaceRef contract = new("Acme.Contract", "IAcmePlugin", "Acme.Contract");
        InterfaceRef builder = new("Acme.Contract", "AcmeBuilder", "Acme.Contract");

        (IReadOnlyList<string> defined, IReadOnlyList<string> unknown) = _Matcher().Match(_Entry([contract, _Module], [
            builder]));

        await Assert.That(defined).IsEmpty();
        await Assert.That(unknown).IsEquivalentTo(["acme"]);
    }

    [Test]
    public async Task AnUnknownKindWithoutAContractInterfaceIsNamedFromItsBuilder()
    {
        InterfaceRef builder = new("Acme", "WidgetBuilder", "Acme");

        (_, IReadOnlyList<string> unknown) = _Matcher().Match(_Entry([_Module], [builder]));

        await Assert.That(unknown).IsEquivalentTo(["widget"]);
    }

    #endregion

    #region Reasons

    [Test]
    public async Task TheReasonNamesOneTwoOrThreeUnknownKinds()
    {
        KindMatcher matcher = _Matcher();

        await Assert.That(matcher.SkipReason(["acme"])).IsEqualTo("needs plugin kind acme, which Test Application does not define");
        await Assert.That(matcher.SkipReason(["acme", "widget"])).IsEqualTo("needs plugin kinds acme and widget, which Test Application does not define");
        await Assert.That(matcher.SkipReason(["acme", "widget", "gadget"]))
            .IsEqualTo("needs plugin kinds acme, widget, and gadget, which Test Application does not define");
    }

    [Test]
    public async Task TheReasonForNoKindAtAllNamesTheApplication() =>
        await Assert.That(_Matcher().SkipReason([])).IsEqualTo("declares no plugin kind; implement a plugin interface of Test Application");

    #endregion

    #region Construction and reflection

    [Test]
    public async Task DuplicateKindNamesThrow() =>
        await Assert.That(() => new KindMatcher([ScanHarness.NetworkInspectorKind(), ScanHarness
            .NetworkInspectorKind()], "Test Application"))
            .Throws<ArgumentException>().WithMessage("Two plugin kinds are named 'networkinspector'. (Parameter 'kinds')");

    [Test]
    public async Task ABuiltInIsMatchedByReflection()
    {
        KindMatcher matcher = _Matcher();

        (IReadOnlyList<string> defined, IReadOnlyList<string> unknown) = matcher.Match(typeof(StandardProtocolsPlugin));
        (IReadOnlyList<string> widgetDefined, IReadOnlyList<string> widgetUnknown) = matcher.Match(
            typeof(WidgetPlugin));

        await Assert.That(defined).IsEquivalentTo(["networkinspector"]);
        await Assert.That(unknown).IsEmpty();
        await Assert.That(widgetDefined).IsEmpty();
        await Assert.That(widgetUnknown).IsEquivalentTo(["widget"]);
    }

    #endregion
}

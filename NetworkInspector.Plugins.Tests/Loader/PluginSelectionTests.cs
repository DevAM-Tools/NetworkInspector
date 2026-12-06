// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The selection on rows built by hand: host fit, built-ins, versions, ties, case, order, and the reason
/// texts.</summary>
internal sealed class PluginSelectionTests
{
    #region Helpers

    /// <summary>Parses a version text that must be semantic.</summary>
    private static SemanticVersion _V(string text) => SemanticVersion.TryParse(text, out SemanticVersion version)
        ? version
        : throw new ArgumentException("not a semantic version: " + text, nameof(text));

    /// <summary>A candidate row.</summary>
    private static ScanRow _Candidate(string name, string version, string path, bool builtIn = false, string? minimum =
        null)
    {
        HostRequirement? requirement = minimum is null
            ? null
            : new HostRequirement(_V(minimum), null);
        PluginIdentity identity = new(name, name, string.Empty, version, requirement?.ToString() ?? string.Empty, ["sample"],
            path, "P.Entry", builtIn);
        ScannedPlugin row = new(identity, path, PluginState.Waiting, null, null);
        return new ScanRow(row, new PluginCandidate(row, _V(version), requirement));
    }

    /// <summary>A non-candidate row (a failed path).</summary>
    private static ScanRow _Failed(string path) => new(new ScannedPlugin(null, path, PluginState.Failed, "Configured plugin path not found.", null),
        null);

    /// <summary>Applies the selection for host 2.0.0 of <c>Sample Application</c>.</summary>
    private static IReadOnlyList<ScannedPlugin> _Apply(params ScanRow[] rows) => PluginSelection.Apply(rows, _V("2.0.0"),
        "Sample Application");

    #endregion

    [Test]
    public async Task NoRowsGiveNoRows() => await Assert.That(_Apply()).IsEmpty();

    [Test]
    public async Task NonCandidateRowsPassThroughUnchanged()
    {
        ScanRow failed = _Failed("/gone");

        await Assert.That(_Apply(failed).Single()).IsSameReferenceAs(failed.Row);
    }

    [Test]
    public async Task AUnfitCandidateIsSkippedBeforeTheNameIsDecided()
    {
        IReadOnlyList<ScannedPlugin> rows = _Apply(_Candidate("P", "2.0.0", "/a"), _Candidate("P", "2.1.0", "/b", minimum: "3.0.0"));

        await Assert.That(rows[0].State).IsEqualTo(PluginState.Waiting);
        await Assert.That(rows[1].Reason).IsEqualTo("needs Sample Application 3.0.0 or newer, this is 2.0.0");
    }

    [Test]
    public async Task TheHighestVersionWinsWhateverTheRowOrder()
    {
        IReadOnlyList<ScannedPlugin> rows = _Apply(_Candidate("P", "1.10.0", "/a"), _Candidate("P", "1.9.0", "/b"), _Candidate("P", "1.2.0",
            "/c"));

        await Assert.That(rows.Select(static row => row.State)).IsEquivalentTo([PluginState.Waiting, PluginState
            .Skipped, PluginState.Skipped],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task EqualVersionsKeepTheFirstRow()
    {
        IReadOnlyList<ScannedPlugin> rows = _Apply(_Candidate("P", "1.0.0", "/a"), _Candidate("P", "1.0.0", "/b"));

        await Assert.That(rows[0].State).IsEqualTo(PluginState.Waiting);
        await Assert.That(rows[1].Reason).IsEqualTo("the same version was found first at /a");
    }

    [Test]
    public async Task NamesCompareIgnoringCase()
    {
        IReadOnlyList<ScannedPlugin> rows = _Apply(_Candidate("Same.Name", "1.0.0", "/a"), _Candidate("same.name", "2.0.0", "/b"));

        await Assert.That(rows[0].Reason).IsEqualTo("superseded by same.name 2.0.0 at /b");
        await Assert.That(rows[1].State).IsEqualTo(PluginState.Waiting);
    }

    [Test]
    public async Task ABuiltInBeatsAHigherVersion()
    {
        IReadOnlyList<ScannedPlugin> rows = _Apply(_Candidate("P", "1.0.0", "/app", builtIn: true), _Candidate("P", "9.0.0", "/b"));

        await Assert.That(rows[0].State).IsEqualTo(PluginState.Waiting);
        await Assert.That(rows[1].Reason).IsEqualTo("a built-in plugin has this name");
    }

    [Test]
    public async Task SeveralBuiltInsOfOneNameCompeteByVersion()
    {
        IReadOnlyList<ScannedPlugin> rows = _Apply(_Candidate("P", "1.0.0", "/app", builtIn: true), _Candidate("P", "2.0.0", "/app2",
            builtIn: true));

        await Assert.That(rows[0].Reason).IsEqualTo("superseded by P 2.0.0 at /app2");
        await Assert.That(rows[1].State).IsEqualTo(PluginState.Waiting);
    }

    [Test]
    public async Task AllCandidatesOfAnUnfitNameAreSkippedWithTheirOwnReasons()
    {
        IReadOnlyList<ScannedPlugin> rows = _Apply(_Candidate("P", "1.0.0", "/a", minimum: "3.0.0"), _Candidate("P", "2.0.0", "/b",
            minimum: "4.0.0"));

        await Assert.That(rows[0].Reason).IsEqualTo("needs Sample Application 3.0.0 or newer, this is 2.0.0");
        await Assert.That(rows[1].Reason).IsEqualTo("needs Sample Application 4.0.0 or newer, this is 2.0.0");
    }

    [Test]
    public async Task TheResultKeepsTheRowOrderAndCount()
    {
        ScanRow[] input = [_Failed("/gone"), _Candidate("B", "1.0.0", "/b"), _Candidate("A", "1.0.0", "/a"), _Candidate("B", "2.0.0", "/c")];

        IReadOnlyList<ScannedPlugin> rows = _Apply(input);

        await Assert.That(rows.Select(static row => row.Path)).IsEquivalentTo(["/gone", "/b", "/a", "/c"], CollectionOrdering
            .Matching);
    }

    [Test]
    public async Task SupersededReasonNamesWinnerVersionAndPath()
    {
        IReadOnlyList<ScannedPlugin> rows = _Apply(_Candidate("Test.Healthy", "1.2.0", "/x/plugin-1.2.0.dll"), _Candidate("Test.Healthy", "2.0.0", "/x/plugin-2.0.0.dll"));

        await Assert.That(rows[0].Reason).IsEqualTo("superseded by Test.Healthy 2.0.0 at /x/plugin-2.0.0.dll");
    }

    [Test]
    public async Task TheReasonUsesTheVersionWithoutBuildMetadata()
    {
        IReadOnlyList<ScannedPlugin> rows = _Apply(_Candidate("P", "1.0.0", "/a"), _Candidate("P", "2.0.0+abc", "/b"));

        await Assert.That(rows[0].Reason).IsEqualTo("superseded by P 2.0.0 at /b");
    }
}

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>The command <c>ui.details.resize</c> over the whole core: the stored share, <c>ui.state</c>, the refusals,
/// and the
/// scheduled save. In-process with a temporary settings folder (Contained).</summary>
[Category("Slow")] // Slow by design: every test composes the whole core.
public sealed class DetailsSharesCommandTests
{
    #region Helpers

    /// <summary>The share stored for a page, read from the part.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>The part's value.</returns>
    private static DetailsShares _Shares(CoreComposition core) => core.Parts.Runtime.Ui.Details.Part.Value;

    #endregion

    #region Change

    [Test]
    public async Task ResizeStoresTheSharePerPageAndUiStateShowsIt()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);

        _ = await core.Commands.Run("ui.details.resize", "{\"page\":\"messages\",\"share\":0.5}");
        _ = await core.Commands.Run("ui.details.resize", "{\"page\":\"jobs\",\"share\":0.15}");
        JsonCommandAnswer last = await core.Commands.Run("ui.details.resize", "{\"page\":\"messages\",\"share\":0.85}");
        DetailsResizeResult result = Expect.NotNull(JsonSerializer.Deserialize<DetailsResizeResult>(Expect.NotNull(last
            .ResultJson), BaseJson.Options));
        UiStateResult state = Expect.NotNull(JsonSerializer.Deserialize<UiStateResult>(Expect.NotNull((await core
            .Commands.Run("ui.state")).ResultJson),
            BaseJson.Options));
        JsonElement byPage = state.Parts.GetProperty("ui.detailsShares").GetProperty("value").GetProperty("byPage");

        await Assert.That(result).IsEqualTo(new DetailsResizeResult("messages", 0.85));
        await Assert.That(_Shares(core).ByPage.Count).IsEqualTo(2);
        await Assert.That(_Shares(core).ShareOf("messages")).IsEqualTo(0.85);
        await Assert.That(_Shares(core).ShareOf("jobs")).IsEqualTo(0.15);
        await Assert.That(byPage.GetProperty("messages").GetDouble()).IsEqualTo(0.85);
        await Assert.That(byPage.GetProperty("jobs").GetDouble()).IsEqualTo(0.15);
    }

    [Test]
    public async Task ResizeSchedulesASaveOfTheUiStateFile()
    {
        using TempFolder folder = new();
        ManualTimeProvider time = new();
        await using CoreComposition core = await new SampleUi().BuildAsync(folder.Path, StartMode.Web,
            configure: builder => builder.Time = time);
        await TestComposition.AcceptAndLoadAsync(core);
        string file = folder.Combine("ui-state.json");

        await Assert.That((await core.Commands.Run("ui.details.resize", "{\"page\":\"messages\",\"share\":0.5}")).Ok).IsTrue();
        bool savedBefore = File.Exists(file) && (await File.ReadAllTextAsync(file)).Contains("\"messages\":0.5", StringComparison
            .Ordinal);
        time.Advance(TimeSpan.FromSeconds(1));

        await Assert.That(savedBefore).IsFalse();
        await Assert.That(await File.ReadAllTextAsync(file)).Contains("\"detailsShares\":{\"messages\":0.5}");
    }

    #endregion

    #region Refusals

    [Test]
    public async Task UnknownOrHiddenPageIsRefusedNamingPage()
    {
        using TempFolder folder = new();
        SampleUi sample = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path, builder =>
        {
            sample.Declare(builder);
            builder.Pages.Hide("commands");
        });
        await TestComposition.AcceptAndLoadAsync(core);
        long version = core.Parts.Runtime.Ui.Details.Part.Version;

        CommandError unknown = Expect.Error(await core.Commands.Run("ui.details.resize", "{\"page\":\"nowhere\",\"share\":0.5}"));
        CommandError hidden = Expect.Error(await core.Commands.Run("ui.details.resize", "{\"page\":\"commands\",\"share\":0.5}"));

        await Assert.That(unknown.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(unknown.Parameter).IsEqualTo("page");
        await Assert.That(unknown.Message).StartsWith("Unknown page 'nowhere'. Pages: ");
        await Assert.That(hidden.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(hidden.Message).StartsWith("Unknown page 'commands'. Pages: ");
        await Assert.That(core.Parts.Runtime.Ui.Details.Part.Version).IsEqualTo(version);
    }

    [Test]
    public async Task ShareOutOfRangeIsRefusedNamingShare()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        long version = core.Parts.Runtime.Ui.Details.Part.Version;

        foreach (string share in new[] { "0.1499", "0.8501", "2", "0", "-0.4" })
        {
            CommandError error = Expect.Error(await core.Commands.Run("ui.details.resize", Invariant($"{{\"page\":\"messages\",\"share\":{share}}}")));

            await Assert.That(error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
            await Assert.That(error.Parameter).IsEqualTo("share");
            await Assert.That(error.Message).IsEqualTo("share must be a number from 0.15 to 0.85.");
        }

        await Assert.That(core.Parts.Runtime.Ui.Details.Part.Version).IsEqualTo(version);
    }

    [Test]
    public async Task PageOverTheLengthIsRefusedNamingPage()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        string page = new('m', 257);

        CommandError error = Expect.Error(await core.Commands.Run("ui.details.resize", Invariant($"{{\"page\":\"{page}\",\"share\":0.5}}")));

        await Assert.That(error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(error.Parameter).IsEqualTo("page");
        await Assert.That(error.Message).IsEqualTo("The parameter page holds 257 characters; the most is 256.");
    }

    [Test]
    public async Task ResizeBeforeAcceptanceIsRefused()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().BuildAsync(folder.Path);

        CommandError error = Expect.Error(await core.Commands.Run("ui.details.resize", "{\"page\":\"messages\",\"share\":0.5}"));

        await Assert.That(error.Code).IsEqualTo(CommandErrorCode.LicenseNotAccepted);
        await Assert.That(core.Parts.Runtime.Ui.Details.Part.Value).IsSameReferenceAs(DetailsShares.Empty);
    }

    #endregion
}

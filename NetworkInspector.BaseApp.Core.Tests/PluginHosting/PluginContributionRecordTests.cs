// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.PluginHosting;

/// <summary>What <see cref="BasePluginBuilder"/> records for each kind of contribution: the name and the English
/// description the
/// Plugins page and <c>plugins.list</c> show, read when the plugin stages the contribution.</summary>
/// <remarks>
/// Host effect: Contained (the composition writes only into the test's own temporary folder). Sync: the descriptions of
/// <see cref="BasePluginBuilder"/> (the expected texts below).</remarks>
[Category("Slow")] // Slow by design: every test composes the whole core and loads plugins.
public sealed class PluginContributionRecordTests
{
    #region Helpers

    /// <summary>Composes with the given built-ins, accepts, and loads.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="plugins">Adds the built-ins.</param>
    /// <returns>The composition.</returns>
    private static async Task<CoreComposition> _ComposeAsync(TempFolder folder, Action<PluginKindRegistry> plugins)
    {
        CoreComposition core = await TestComposition.BuildAsync(folder.Path, builder => TestComposition.WithTestKind(
            builder, plugins));
        await TestComposition.AcceptAndLoadAsync(core);
        return core;
    }

    /// <summary>The row of a plugin.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="name">The unique name.</param>
    /// <returns>The row.</returns>
    private static PluginRow _Row(CoreComposition core, string name) => core.Plugins.Rows().Single(row => row.Name
        == name);

    /// <summary>The items of a row as <c>kind|name|description</c>, in record order.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The lines.</returns>
    private static string[] _Lines(PluginRow row) => [.. row.Items.Select(static item => item.Kind + "|" + item.Name + "|"
        + item.Description)];

    #endregion

    #region Every core kind

    [Test]
    public async Task EveryCoreKindIsRecordedWithItsNameAndEnglishDescription()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeAsync(folder, static kinds => kinds
            .AddBuiltIn<RecordEveryKindPlugin>());

        PluginRow row = _Row(core, "Test.RecordEveryKind");
        string[] lines = _Lines(row);

        await Assert.That(row.State).IsEqualTo(PluginState.Loaded).Because(row.Reason ?? string.Empty);
        await Assert.That(lines).IsEquivalentTo([
            "command|record.run|Answers done; the recorded action runs it.",
            "texts|RecordTexts|English texts of RecordTexts",
            "page|record.page|Recorded page",
            "page|record.missing|A page without an English title",
            "page|record.blank|A page without an English title",
            "popup|record.popup|Recorded popup",
            "widget|record.widget|Recorded widget",
            "settings|record.one|1 setting",
            "settings|record.two|2 settings",
            "settings|record.empty|0 settings",
            "settings|application|1 setting outside a group of their own",
            "status|record.count|Status value reported by app.status (type Int32)",
            "closeimpact|closeimpact1|Lines that say what closing the application would end",
            "closingwork|record.closing|Work that runs first when the application ends",
            "subjectkind|recordthing|Recorded thing",
            "action|Run the record|Runs the record command",
            "action|record.blank|Runs the command record.run",
        ], CollectionOrdering.Matching).Because(string.Join('\n', lines));
    }

    #endregion

    #region Recording never changes the outcome

    [Test]
    public async Task ThrowingSettingsRegistrationFailsAtTheCommitAsBefore()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeAsync(folder, static kinds => kinds
            .AddBuiltIn<RecordThrowingSettingsPlugin>());

        PluginRow row = _Row(core, "Test.RecordThrowingSettings");

        await Assert.That(row.State).IsEqualTo(PluginState.Failed);
        await Assert.That(row.Reason).Contains("The settings of Record Throwing Settings Plugin cannot be registered: ");
        await Assert.That(row.Reason).Contains("settings boom");
        await Assert.That(row.Items).IsEmpty();
    }

    [Test]
    public async Task TranslationPassedAsEnglishFailsAtTheCommitAsBefore()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeAsync(folder, static kinds => kinds
            .AddBuiltIn<RecordTranslationAsEnglishPlugin>());

        PluginRow row = _Row(core, "Test.RecordTranslationAsEnglish");

        await Assert.That(row.State).IsEqualTo(PluginState.Failed);
        await Assert.That(row.Reason).Contains("GermanRecordTexts is a translation; Add takes the English texts RecordTexts.");
        await Assert.That(row.Items).IsEmpty();
    }

    #endregion
}

/// <summary>The texts of <see cref="RecordEveryKindPlugin"/>: its own titles, read before its commit publishes
/// them.</summary>
public class RecordTexts : TextSet
{
    /// <summary>The page title.</summary>
    public virtual string PageTitle => "Recorded page";

    /// <summary>The widget title.</summary>
    public virtual string WidgetTitle => "Recorded widget";

    /// <summary>A title of white space only.</summary>
    public virtual string Blank => "  ";
}

/// <summary>A German translation of <see cref="RecordTexts"/>, passed wrongly as the English set by
/// <see cref="RecordTranslationAsEnglishPlugin"/>.</summary>
public sealed class GermanRecordTexts : RecordTexts
{
    /// <inheritdoc/>
    public override string PageTitle => "Aufgezeichnete Seite";
}

/// <summary>A text set nobody adds: a title from it has no English text.</summary>
public class NeverAddedTexts : TextSet
{
    /// <summary>A title nothing can read.</summary>
    public virtual string Title => "Never read";
}

/// <summary>The state of the widget of <see cref="RecordEveryKindPlugin"/>.</summary>
/// <param name="Value">A number.</param>
public sealed record RecordWidgetState(int Value);

/// <summary>A test plugin with one contribution of every kind the core builder records, plus the fallbacks: a page
/// whose title names
/// a set nobody added, a page with a blank title, and an action with a blank label and tooltip.</summary>
[PluginEntry("Test.RecordEveryKind", "Record Every Kind Plugin", "One contribution of every kind the core builder records.")]
public sealed class RecordEveryKindPlugin : ITestPlugin
{
    /// <summary>The owner text of its declarations.</summary>
    private const string _Owner = "Record Every Kind Plugin";

    /// <summary><c>record.run</c>: answers done; the actions run it.</summary>
    public static CommandDefinition<NoParameters, Done> Run { get; } = new("record.run", "Answers done; the recorded action runs it.", CommandKind.Read);

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Run, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        RecordTexts texts = new();
        builder.AddTexts(texts);
        builder.AddPage(new PageDeclaration("record.page", LocalText.Of<RecordTexts>(static t => t.PageTitle), "bug", MenuPlace
            .Application, 0,
            false, null, _Owner));
        builder.AddPage(new PageDeclaration("record.missing", LocalText.Of<NeverAddedTexts>(static t => t.Title), "bug", MenuPlace
            .Application, 1,
            false, null, _Owner));
        builder.AddPage(new PageDeclaration("record.blank", LocalText.Of<RecordTexts>(static t => t.Blank), "bug", MenuPlace
            .Application, 2,
            false, null, _Owner));
        builder.AddPopupType(new PopupType<NoParameters, Done>("record.popup", LocalText.Fixed("Recorded popup"), _Owner));
        builder.AddWidgetType(new WidgetType<RecordWidgetState>("record.widget", LocalText.Of<RecordTexts>(static t => t
            .WidgetTitle), 10,
            new RecordWidgetState(1), _Owner));
        builder.AddSettings(SettingScopeId.Application, static registrar =>
        {
            registrar.RegisterGroup("record.one", "Record one", "The first group of the Record Every Kind Plugin.");
            _ = registrar.RegisterSetting(Setting.Bool("record.one.flag", "Record one flag", "record.one", false, "A flag that changes nothing."));
            registrar.RegisterGroup("record.two", "Record two", "The second group of the Record Every Kind Plugin.");
            _ = registrar.RegisterSetting(Setting.Bool("record.two.first", "Record two first", "record.two", false, "A flag that changes nothing."));
            _ = registrar.RegisterSetting(Setting.Bool("record.two.second", "Record two second", "record.two", false, "A flag that changes nothing."));
            registrar.RegisterGroup("record.empty", "Record empty", "A group without settings.");
            _ = registrar.RegisterSetting(Setting.Bool("record.loose", "Record loose", string.Empty, false, "A flag outside a group of its own."));
        });
        builder.AddStatusField("record.count", static () => 1);
        builder.AddCloseImpact(static () => []);
        builder.AddClosingWork("record.closing", static _ => Task.CompletedTask);
        builder.AddSubjectKind("recordthing", LocalText.Fixed("Recorded thing"));
        builder.AddAction(new ActionDefinition("record.act", LocalText.Fixed("Run the record"), null, LocalText.Fixed("Runs the record command"),
            "recordthing", Run.Name, static _ => "{}"));
        builder.AddAction(new ActionDefinition("record.blank", LocalText.Fixed(" "), null, LocalText.Fixed(string.Empty), null, Run
            .Name,
            static _ => "{}"));
    }
}

/// <summary>A test plugin whose settings registration throws: recording its groups must not change that the commit
/// refuses it.</summary>
[PluginEntry("Test.RecordThrowingSettings", "Record Throwing Settings Plugin", "Its settings registration throws.")]
public sealed class RecordThrowingSettingsPlugin : ITestPlugin
{
    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddSettings(SettingScopeId.Application, static _ => throw new InvalidOperationException("settings boom"));
    }
}

/// <summary>A test plugin that passes a translation as the English set: staging its texts for the record must not
/// refuse it earlier
/// than the commit does.</summary>
[PluginEntry("Test.RecordTranslationAsEnglish", "Record Translation As English Plugin", "Passes a translation as the English texts.")]
public sealed class RecordTranslationAsEnglishPlugin : ITestPlugin
{
    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddTexts<RecordTexts>(new GermanRecordTexts());
    }
}

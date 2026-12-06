// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins.PluginsPage;

/// <summary>A test plugin with exactly one contribution of every kind a sample plugin can add: a command, a page, a
/// popup, a widget, a
/// settings group, a status field, a status item, an app menu entry, an app menu submenu, an action, a subject kind, a
/// close line,
/// a piece of closing work, Welcome content, and a text set. <c>plugins.list</c> must count each of the fifteen kinds
/// once for it.</summary>
/// <remarks>Every part is quiet where it shows: the status item reads null (hidden), the close line provider answers no
/// line, the
/// closing work does nothing, the popup and the widget are never opened or placed by a test. The command is the one the
/// action and
/// the menu entry run, so it is still the one command.
/// Sync: PluginContributionsTests (the plugin name and the fifteen kinds).
/// </remarks>
[PluginEntry("testplugins.pluginspage.everykind", "Every Kind Plugin", "Adds exactly one contribution of every kind a sample plugin can add.")]
public sealed class EveryKindPlugin : ISamplePlugin
{
    /// <summary>The subject kind of the plugin, which its action names.</summary>
    private const string _SubjectKind = "everykindthing";

    /// <summary>The settings group of the plugin, which holds its one setting.</summary>
    private const string _Group = "pluginspage.everykind";

    /// <summary><c>pluginspage.everykind.run</c>: answers done; the action and the app menu entry run it.</summary>
    public static CommandDefinition<NoParameters, Done> Run { get; } = new("pluginspage.everykind.run",
        "Answers done; the action and the app menu entry of the Every Kind Plugin run it.", CommandKind.Read);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // The core kinds: the command, the texts, the settings group, the status field, the close line.
        builder.AddCommand(Run, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        EveryKindTexts texts = new();
        builder.AddTexts(texts);
        builder.AddSettings(SettingScopeId.Application, static registrar =>
        {
            registrar.RegisterGroup(_Group, "Every Kind Plugin", "The one settings group of the Every Kind Plugin.");
            _ = registrar.RegisterSetting(Setting.Bool("pluginspage.everykind.flag", "Every kind flag", _Group, false,
                "A flag of the Every Kind Plugin that changes nothing."));
        });
        builder.AddStatusField("pluginsPage.everyKind", static () => 1);
        builder.AddCloseImpact(static () => []);
        builder.AddClosingWork("pluginspage.everykind.closing", static _ => Task.CompletedTask);

        // The subject kind and the action for it, which runs the command.
        builder.AddSubjectKind(_SubjectKind, LocalText.Fixed("Every kind thing"));
        builder.AddAction(new ActionDefinition("pluginspage.everykind.act", LocalText.Fixed("Run every kind"), null,
            LocalText.Fixed("Runs the command of the Every Kind Plugin"), _SubjectKind, Run.Name, static _ => "{}"));

        // The web kinds: the page, the popup, the widget, the status item, the app menu entry in the submenu whose
        // parts the plugin
        // declares, the Welcome content.
        builder.AddPage<PluginsPageTestPage>(new PageDeclaration("pluginspage-every", LocalText.Fixed("Every kind page"), Icons.Plugins,
            MenuPlace.Application, 913, ReachableBeforeAcceptance: false, ParametersType: null, builder.Plugin.Name));
        builder.AddPopup<EveryKindPopup, NoParameters, Done>(new PopupType<NoParameters, Done>("pluginsPage.everyKind",
            LocalText.Fixed("Every kind popup"), builder.Plugin.UiName));
        builder.AddWidget<EveryKindWidget, EveryKindWidgetState>(new WidgetType<EveryKindWidgetState>("pluginsPage.everyKind",
            LocalText.Fixed("Every kind widget"), 14, new EveryKindWidgetState(1), builder.Plugin.UiName));
        _ = builder.AddStatusItem("pluginspage.everykind", 10, static () => null);
        builder.AddMenuEntry(new AppMenuEntry("Every kind menu/Every kind entry", LocalText.Fixed("Every kind entry"), Run.Name, null,
            builder.Plugin.Name));
        builder.AddMenuSubmenu(new AppMenuSubmenu("Every kind menu", LocalText.Fixed("Every kind submenu")));
        builder.AddWelcomeContent<EveryKindWelcome>();
    }
}

/// <summary>The one text set of <see cref="EveryKindPlugin"/>.</summary>
public class EveryKindTexts : TextSet
{
    /// <summary>A title that nothing shows.</summary>
    public virtual string Title => "Every kind";
}

/// <summary>The state of the widget of <see cref="EveryKindPlugin"/>.</summary>
/// <param name="Value">A number the widget shows.</param>
public sealed record EveryKindWidgetState(int Value);

/// <summary>The view of the widget of <see cref="EveryKindPlugin"/>: one line with its value.</summary>
/// <remarks>Built in C# rather than Razor: one paragraph needs no markup file.</remarks>
public sealed class EveryKindWidget : WidgetView<EveryKindWidgetState>
{
    /// <summary>Renders <c>&lt;p&gt;Every kind {value}&lt;/p&gt;</c>.</summary>
    /// <param name="builder">The render tree.</param>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "p");
        builder.AddContent(1, "Every kind ");
        builder.AddContent(2, State.Value);
        builder.CloseElement();
    }
}

/// <summary>The view of the popup of <see cref="EveryKindPlugin"/>: one line; its OK button is the frame's.</summary>
/// <remarks>Built in C# rather than Razor: one paragraph needs no markup file.</remarks>
public sealed class EveryKindPopup : PopupView<NoParameters, Done>
{
    /// <summary>Renders <c>&lt;p&gt;Every kind popup&lt;/p&gt;</c>.</summary>
    /// <param name="builder">The render tree.</param>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "p");
        builder.AddContent(1, "Every kind popup");
        builder.CloseElement();
    }
}

/// <summary>The Welcome content of <see cref="EveryKindPlugin"/>: one line.</summary>
/// <remarks>Built in C# rather than Razor: one paragraph needs no markup file.</remarks>
public sealed class EveryKindWelcome : ComponentBase
{
    /// <summary>Renders <c>&lt;p&gt;Every kind welcome&lt;/p&gt;</c>.</summary>
    /// <param name="builder">The render tree.</param>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "p");
        builder.AddContent(1, "Every kind welcome");
        builder.CloseElement();
    }
}

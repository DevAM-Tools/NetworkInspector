// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins;

/// <summary>A test plugin that adds the app menu entry <c>Run test command</c> and fails in its start while the setting
/// <c>testplugins.menufail.failStart</c> is on (a test passes <c>--set testplugins.menufail.failStart=true</c>): the
/// menu must keep
/// the entry, disabled, with a tooltip that names the plugin and its failed start.</summary>
/// <remarks>
/// Off by default, so the other tests that load this assembly see a plugin that starts. Sync: AppMenuEntriesTests (the
/// node keys, the setting, the tooltip).</remarks>
[PluginEntry("testplugins.menufail", "Menu Fail Plugin", "Adds Run test command and fails in its start while testplugins.menufail.failStart is on.")]
public sealed class MenuFailPlugin : ISamplePlugin
{
    /// <summary>The setting that makes the start fail.</summary>
    private const string _FailStartKey = "testplugins.menufail.failStart";

    /// <summary><c>testplugins.menufail.run</c>: answers done; the entry <c>Run test command</c> runs it.</summary>
    public static CommandDefinition<NoParameters, Done> RunTest { get; } = new("testplugins.menufail.run",
        "Answers done; the app menu entry Run test command of the Menu Fail Plugin runs it.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(RunTest, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        builder.AddMenuEntry(new AppMenuEntry("Run test command", LocalText.Fixed("Run test command"), RunTest.Name, null, builder.Plugin.Name));
        builder.AddSettings(SettingScopeId.Application, static registrar =>
        {
            registrar.RegisterGroup("testplugins.menufail", "Menu Fail Plugin", "The settings of the Menu Fail Plugin.");
            _ = registrar.RegisterSetting(NetworkInspector.Settings.Setting.Bool(_FailStartKey, "Fail in the start", "testplugins.menufail", false,
                "Makes the start of the Menu Fail Plugin throw."));
        });
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">While <c>testplugins.menufail.failStart</c> is on, on
    /// purpose.</exception>
    public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.ApplicationSettings.GetBoolSetting(_FailStartKey) == true
            ? throw new InvalidOperationException("The menu fail plugin failed to start on purpose.")
            : ValueTask.CompletedTask;
    }
}

/// <summary>A test plugin with the page <c>menu-live</c>, which resolves <see cref="AppMenuEntries"/> from the services
/// and adds an
/// entry under the plugin's own name while the application runs: the base must refuse it with a sentence, which the
/// page shows.</summary>
/// <remarks>Sync: AppMenuLiveTests (the page id, data-test=menu-live-refusal).</remarks>
[PluginEntry("testplugins.menulive", "Menu Live Plugin", "A page that tries to add an app menu entry while the application runs.")]
public sealed class MenuLivePlugin : ISamplePlugin
{
    /// <summary>The plugin's unique name, the owner of the entry it tries to add.</summary>
    internal const string Name = "testplugins.menulive";

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddPage<MenuLivePage>(new PageDeclaration("menu-live", LocalText.Fixed("Menu live"), Icons.Menu, MenuPlace.Application,
            420,
            ReachableBeforeAcceptance: false, ParametersType: null, builder.Plugin.Name));
    }
}

/// <summary>The page of <see cref="MenuLivePlugin"/>: tries the add once and shows the refusal's message.</summary>
public partial class MenuLivePage
{
    /// <summary>The runtime entries of the application, resolved from the services as any component can.</summary>
    [Inject]
    private AppMenuEntries _Entries { get; set; } = null!;

    /// <summary>The refusal's message, or <c>accepted</c> when the base took the entry (then removed again at
    /// once).</summary>
    private string _Refusal = string.Empty;

    /// <summary>Tries to add <c>Sample/Plugin entry</c> under the plugin's own name.</summary>
    protected override void OnInitialized()
    {
        try
        {
            using IDisposable added = _Entries.Add(new AppMenuEntry("Sample/Plugin entry", LocalText.Fixed("Plugin entry"), null, null,
                MenuLivePlugin.Name));
            _Refusal = "accepted";
        }
        catch (ArgumentException refusal)
        {
            _Refusal = refusal.Message;
        }
    }
}

/// <summary>A test plugin with two app menu entries: <c>Throwing check</c>, whose enabled check throws once
/// <c>testplugins.menucheck.arm</c> ran, and <c>Still here</c>, whose check never throws. The menu must leave the
/// throwing entry
/// out with one Error and keep the rest.</summary>
/// <remarks>Thread safety: the armed flag is written once by the command and read by the windows' checks; one plugin
/// instance per
/// run, so the flag is the instance's own (a volatile field). Unarmed by default, so the other tests that load this
/// assembly see no
/// Error. Sync: AppMenuEntriesTests (the node keys, the Error text).</remarks>
[PluginEntry("testplugins.menucheck", "Menu Check Plugin", "An app menu entry whose enabled check throws after it is armed.")]
public sealed class MenuCheckPlugin : ISamplePlugin
{
    /// <summary>Whether the check of <c>Throwing check</c> throws.</summary>
    private volatile bool _Armed;

    /// <summary><c>testplugins.menucheck.arm</c>: the enabled check of <c>Throwing check</c> throws at the next opening
    /// of the menu.</summary>
    public static CommandDefinition<NoParameters, Done> Arm { get; } = new("testplugins.menucheck.arm",
        "Arms the app menu entry Throwing check: its enabled check throws at the next opening of the app menu.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Arm, (_, _) =>
        {
            _Armed = true;
            return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
        });
        builder.AddMenuEntry(new AppMenuEntry("Throwing check", LocalText.Fixed("Throwing check"), Arm.Name, null, builder.Plugin.Name)
        {
            State = _State,
        });
        builder.AddMenuEntry(new AppMenuEntry("Still here", LocalText.Fixed("Still here"), Arm.Name, null, builder.Plugin.Name)
        {
            State = static () => new MenuEntryState(),
        });
    }

    /// <summary>The state of <c>Throwing check</c>: enabled until armed.</summary>
    /// <returns>The state.</returns>
    /// <exception cref="InvalidOperationException">Once armed, on purpose.</exception>
    private MenuEntryState _State() => _Armed
        ? throw new InvalidOperationException("The menu check failed on purpose.")
        : new();
}

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Helpers;

/// <summary>
/// The parts of a command pipeline without the composition: a settings manager with every base limit and base setting,
/// a hub
/// without log, a license gate the test opens, a command registry the test fills, the plugin seam with
/// <c>plugins.callTimeout</c>
/// at 1 s, a job manager, status fields, and a command journal in the harness folder. Not thread-safe while it is
/// built; the
/// pipeline it builds is.
/// </summary>
internal sealed class CoreHarness : IAsyncDisposable
{
    /// <summary>The temporary folder of the settings and the journal.</summary>
    private readonly TempFolder _Folder = new();

    /// <summary>Whether <see cref="RegisterBaseCommands"/> ran, so <see cref="BuildPipeline"/> binds the base
    /// services.</summary>
    private bool _BaseRegistered;

    /// <summary>Creates the harness.</summary>
    /// <param name="mode">How the application runs.</param>
    internal CoreHarness(StartMode mode = StartMode.NoUi)
    {
        Mode = mode;
        SettingsStorageLayout harnessLayout = SettingsStorageLayout.Create("HarnessApp");
        Settings = new SettingsManager(
            SettingsManagerFactory.ResolveApplicationPath(harnessLayout, _Folder.Path),
            harnessLayout);
        BaseSettings.RegisterGroups(Settings);
        SettingsRegistrar registrar = new(Settings);
        foreach ((LimitDefinition definition, SettingActivation activation) in BaseAppLimits.Registrations)
        {
            _ = registrar.RegisterLimit(definition, activation);
        }

        BaseSettings.RegisterApplication(registrar);
        SetLimit(PluginLimits.CallTimeout, "1 s");
        Messages = new MessageHub(Time, LimitOf(BaseAppLimits.MessagesEntries), LimitOf(BaseAppLimits.MessagesTextSize),
            null,
            () => Settings.GetBoolSetting(BaseSettings.MessagesStackTraces) == true);
        Targets = new TargetRegistry(new Dictionary<string, LocalText>(), new Dictionary<string, string>(), Messages);
        Containment = new PluginContainment(LimitOf(PluginLimits.AbandonedCalls), LimitOf(PluginLimits.CallTimeout),
            PluginLimitTexts.WithChangeHint(BaseAppLimits.ChangeHint), Messages, static name => name);
        Jobs = new JobManager(
            Time,
            LimitOf(JobsLimits.EndedKept),
            LimitOf(JobsLimits.MaxActive),
            LimitOf(JobsLimits.MaxQueued),
            BaseAppLimits.ChangeHint);
        Status.AttachMessages(Messages);
        Services = new BaseServices(Identity, mode, Messages, Jobs, Texts, Status, Commands,
            new ReadPaging(LimitOf(BaseAppLimits.AgentPageRows), LimitOf(BaseAppLimits.AgentPageDataSize), BaseJson
                .Options),
            LimitOf(BaseAppLimits.JobsTextLength), LimitOf(BaseAppLimits.UiFilterPatternSize));
        Journal = new CommandJournal(JournalFolder, () => Settings.GetBoolSetting(BaseSettings.CommandsJournalEnabled)
            == true,
            LimitOf(BaseAppLimits.CommandsJournalFileSize), LimitOf(BaseAppLimits.CommandsJournalFiles), LimitOf(
                BaseAppLimits.CommandsJournalLineSize),
            Messages, Time);
    }

    /// <summary>Who the harness application is.</summary>
    internal ApplicationIdentity Identity { get; } = new("Harness.App", "Harness App", "HarnessApp", "1.2.3");

    /// <summary>How the application runs.</summary>
    internal StartMode Mode { get; }

    /// <summary>The clock.</summary>
    internal ManualTimeProvider Time { get; } = new();

    /// <summary>The application settings with every base limit and base setting.</summary>
    internal SettingsManager Settings { get; }

    /// <summary>The hub, without log file; it keeps stack traces while the harness setting <c>messages.stackTraces</c>
    /// is on.</summary>
    internal MessageHub Messages { get; }

    /// <summary>The license gate.</summary>
    internal TestGate Gate { get; } = new();

    /// <summary>The registry the test fills before <see cref="BuildPipeline"/>.</summary>
    internal CommandRegistry Commands { get; } = new();

    /// <summary>The actions the test adds before <see cref="BuildPipeline"/>, owner the harness application; frozen and
    /// bound with the
    /// base commands.</summary>
    internal ActionRegistry Actions { get; } = new("Harness App");

    /// <summary>The plugin seam.</summary>
    internal PluginContainment Containment { get; }

    /// <summary>The job manager.</summary>
    internal JobManager Jobs { get; }

    /// <summary>The text registry (English and German).</summary>
    internal TextRegistry Texts { get; } = new();

    /// <summary>The status fields.</summary>
    internal StatusRegistry Status { get; } = new();

    /// <summary>What the base command handlers read.</summary>
    internal BaseServices Services { get; }

    /// <summary>The command journal.</summary>
    internal CommandJournal Journal { get; }

    /// <summary>The harness folder.</summary>
    internal string Folder => _Folder.Path;

    /// <summary>The journal folder.</summary>
    internal string JournalFolder => Path.Combine(_Folder.Path, "journal");

    /// <summary>The target instances; set by <see cref="BuildPipeline"/>.</summary>
    internal TargetRegistry Targets { get; private set; }

    /// <summary>The live holder of a limit.</summary>
    /// <param name="definition">The limit.</param>
    /// <returns>The holder.</returns>
    internal Limit LimitOf(LimitDefinition definition) => Expect.NotNull(Settings.GetLiveLimit(definition.Key));

    /// <summary>Sets a limit by text and applies it.</summary>
    /// <param name="definition">The limit.</param>
    /// <param name="text">The value text, for example <c>off</c> or <c>10</c>.</param>
    internal void SetLimit(LimitDefinition definition, string text) => Set(definition.Key, text);

    /// <summary>Sets a setting by text and applies it.</summary>
    /// <param name="key">The full key.</param>
    /// <param name="text">The value text.</param>
    internal void Set(string key, string text)
    {
        Setting setting = Expect.NotNull(Settings.GetSetting(key));
        if (!SettingValueText.TryParse(setting, text, out SettingValue value, out SettingProblem? problem) || !setting
            .TrySetPendingValue(value, out problem))
        {
            throw new InvalidOperationException(problem?.Message);
        }

        _ = Settings.ApplyChanges();
    }

    /// <summary>Registers the base command families of the core.</summary>
    internal void RegisterBaseCommands()
    {
        BaseCommandSet.RegisterCore(Commands, Services);
        _BaseRegistered = true;
    }

    /// <summary>Registers the base fixture commands and the base command families, then builds the pipeline.</summary>
    /// <param name="commands">The fixture commands.</param>
    /// <returns>The pipeline.</returns>
    internal CommandPipeline BuildWithBase(TestCommands commands)
    {
        commands.RegisterBase(Commands);
        RegisterBaseCommands();
        return BuildPipeline();
    }

    /// <summary>Freezes the registry and builds the pipeline.</summary>
    /// <returns>The pipeline.</returns>
    /// <exception cref="InvalidOperationException">The registry refused a declaration.</exception>
    internal CommandPipeline BuildPipeline()
    {
        if (!Commands.TryFreeze(out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        Targets = new TargetRegistry(Commands.TargetKindNames, Commands.TargetKindResets, Messages);
        CommandPipeline pipeline = new(new CommandPipelineParts(Commands, Targets, Messages, Gate, Time, LimitOf(
            BaseAppLimits.CommandsQueuePerTarget),
            LimitOf(BaseAppLimits.CommandsParametersSize), LimitOf(BaseAppLimits.CommandsLogEntries), LimitOf(
                BaseAppLimits.CommandsLogEntrySize), Mode,
            Containment, Journal, Identity.DisplayName));
        if (_BaseRegistered)
        {
            if (!Actions.TryFreeze(Commands, out string? actionProblem))
            {
                throw new InvalidOperationException(actionProblem);
            }

            Actions.Attach(Containment, Messages);
            Services.Pipeline = pipeline;
            Services.Containment = Containment;
            Services.Targets = Targets;
            Services.Actions = Actions;
        }

        return pipeline;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Journal.DisposeAsync();
        await Jobs.DisposeAsync();
        Settings.Dispose();
        _Folder.Dispose();
    }
}

/// <summary>A license gate the test opens and closes. Thread-safe (one volatile flag).</summary>
internal sealed class TestGate : ICommandGate
{
    /// <summary>Whether the gate is open.</summary>
    private volatile bool _Open = true;

    /// <inheritdoc/>
    public bool IsOpen => _Open;

    /// <summary>Opens or closes the gate.</summary>
    /// <param name="open">Whether it is open.</param>
    internal void Set(bool open) => _Open = open;
}

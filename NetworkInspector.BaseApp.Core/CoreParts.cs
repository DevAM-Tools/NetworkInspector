// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core;

/// <summary>
/// The services of one composition, filled by <see cref="CoreBuilder.BuildAsync"/> and read-only afterwards.
/// </summary>
/// <remarks>Invariant: every member is set before <see cref="CoreBuilder.BuildAsync"/> returns the composition; members
/// are read
/// from other threads only after that return (the awaited task publishes them).</remarks>
/// <param name="identity">Who the application is.</param>
/// <param name="mode">How it runs.</param>
/// <param name="time">The clock of the composition.</param>
/// <param name="settingsFolder">The fully qualified settings folder root.</param>
/// <param name="layout">The settings layout.</param>
/// <param name="applicationSettings">The application settings manager.</param>
/// <param name="overrides">The run overrides.</param>
/// <param name="messages">The message hub.</param>
/// <param name="log">The log file, or <see langword="null"/>.</param>
/// <param name="texts">The text registry.</param>
/// <param name="jobs">The job manager.</param>
/// <param name="status">The status fields.</param>
/// <param name="services">What the base command handlers read.</param>
/// <param name="runtime">The parts from the plugin scan on.</param>
internal sealed class CoreParts(ApplicationIdentity identity, StartMode mode, TimeProvider time, string settingsFolder,
    SettingsStorageLayout layout, SettingsManager applicationSettings, RunOverrides overrides, MessageHub messages,
        LogFile? log,
    TextRegistry texts, JobManager jobs, StatusRegistry status, BaseServices services, CoreRuntime runtime)
{
    /// <summary>Who the application is.</summary>
    internal ApplicationIdentity Identity { get; } = identity;

    /// <summary>How the application runs.</summary>
    internal StartMode Mode { get; } = mode;

    /// <summary>The clock of the composition.</summary>
    internal TimeProvider Time { get; } = time;

    /// <summary>The fully qualified settings folder root.</summary>
    internal string SettingsFolder { get; } = settingsFolder;

    /// <summary>The settings layout (reserved folders, lock and manifest names).</summary>
    internal SettingsStorageLayout Layout { get; } = layout;

    /// <summary>The application settings manager.</summary>
    internal SettingsManager ApplicationSettings { get; } = applicationSettings;

    /// <summary>The <c>--set</c> values of this run.</summary>
    internal RunOverrides Overrides { get; } = overrides;

    /// <summary>The message hub.</summary>
    internal MessageHub Messages { get; } = messages;

    /// <summary>The log file, or <see langword="null"/> when it could not be opened.</summary>
    internal LogFile? Log { get; } = log;

    /// <summary>The text registry.</summary>
    internal TextRegistry Texts { get; } = texts;

    /// <summary>The job manager.</summary>
    internal JobManager Jobs { get; } = jobs;

    /// <summary>The status fields.</summary>
    internal StatusRegistry Status { get; } = status;

    /// <summary>What the base command handlers read; the composition of the pipeline binds its pipeline and
    /// containment.</summary>
    internal BaseServices Services { get; } = services;

    /// <summary>The parts that exist from the plugin scan on: targets, pipeline, gate, loader, scan, plugins,
    /// containment, journal,
    /// settings, profiles.</summary>
    internal CoreRuntime Runtime { get; } = runtime;

    /// <summary>The live holder of a limit of the application scope.</summary>
    /// <param name="definition">A definition of <see cref="BaseAppLimits.All"/>.</param>
    /// <returns>The live holder.</returns>
    internal Limit LimitOf(LimitDefinition definition) =>
        ApplicationSettings.GetLiveLimit(definition.Key)!; // Non-null: registered in BuildAsync before any reader.
}

/// <summary>The parts of a composition that exist from the plugin scan on. Immutable.</summary>
/// <param name="Targets">The target instances.</param>
/// <param name="Pipeline">The command pipeline.</param>
/// <param name="Gate">The license gate.</param>
/// <param name="Loader">The plugin loader, or <see langword="null"/> when plugins are off.</param>
/// <param name="Scan">The plugin scan (metadata only; empty when plugins are off).</param>
/// <param name="Plugins">The plugin host.</param>
/// <param name="Containment">The plugin seam.</param>
/// <param name="Journal">The command journal.</param>
/// <param name="Settings">The settings service.</param>
/// <param name="Profiles">The profile service.</param>
/// <param name="Ui">The UI parts.</param>
/// <param name="CloseImpact">The close impact providers.</param>
/// <param name="Closing">The closing work of the application and the plugins.</param>
internal sealed record CoreRuntime(TargetRegistry Targets, CommandPipeline Pipeline, LicenseGate Gate,
    PluginLoader? Loader, PluginScan Scan,
    PluginHost Plugins, PluginContainment Containment, CommandJournal Journal, SettingsService Settings,
        ProfileService Profiles, UiRuntime Ui,
    CloseImpactRegistry CloseImpact, ClosingWorkRegistry Closing);

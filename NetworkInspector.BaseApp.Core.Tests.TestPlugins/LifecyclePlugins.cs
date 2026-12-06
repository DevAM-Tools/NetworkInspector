// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.TestPlugins;

/// <summary>The start and stop lines of the lifecycle plugins, in order. Thread-safe: the list is locked.</summary>
public static class LifecycleLog
{
    /// <summary>Guards <see cref="_Lines"/>.</summary>
    private static readonly Lock _Lock = new();

    /// <summary>The lines.</summary>
    private static readonly List<string> _Lines = [];

    /// <summary>The lines so far.</summary>
    public static IReadOnlyList<string> Lines
    {
        get
        {
            lock (_Lock)
            {
                return [.. _Lines];
            }
        }
    }

    /// <summary>Clears the lines; a test calls it first.</summary>
    public static void Clear()
    {
        lock (_Lock)
        {
            _Lines.Clear();
        }
    }

    /// <summary>Adds a line.</summary>
    /// <param name="line">The line.</param>
    public static void Add(string line)
    {
        lock (_Lock)
        {
            _Lines.Add(line);
        }
    }
}

/// <summary>Writes <c>start A</c> and <c>stop A</c>.</summary>
[PluginEntry("Test.LifecycleA", "Lifecycle A Plugin", "Records its start and stop.")]
public sealed class LifecycleAPlugin : ITestPlugin
{
    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder) => ArgumentNullException.ThrowIfNull(builder);

    /// <summary>The context of the start.</summary>
    private IPluginContext? _Context;

    /// <inheritdoc/>
    public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        _Context = context;
        LifecycleLog.Add("start A");
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public ValueTask StopAsync(CancellationToken cancellationToken)
    {
        LifecycleLog.Add(_Context?.Stopping.IsCancellationRequested == true ? "stop A (stopping)" : "stop A");
        return ValueTask.CompletedTask;
    }
}

/// <summary>Writes <c>start B</c> and <c>stop B</c>.</summary>
[PluginEntry("Test.LifecycleB", "Lifecycle B Plugin", "Records its start and stop.")]
public sealed class LifecycleBPlugin : ITestPlugin
{
    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder) => ArgumentNullException.ThrowIfNull(builder);

    /// <summary>The context of the start.</summary>
    private IPluginContext? _Context;

    /// <inheritdoc/>
    public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        _Context = context;
        LifecycleLog.Add("start B");
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public ValueTask StopAsync(CancellationToken cancellationToken)
    {
        LifecycleLog.Add(_Context?.Stopping.IsCancellationRequested == true ? "stop B (stopping)" : "stop B");
        return ValueTask.CompletedTask;
    }
}

/// <summary>Declares the profile setting <c>settingsplugin.level</c> in its own group and records the context it
/// got.</summary>
[PluginEntry("Test.SettingsPlugin", "Settings Plugin", "Declares a profile setting.")]
public sealed class SettingsPlugin : ITestPlugin
{
    /// <summary>The key of its setting.</summary>
    public const string LevelKey = "settingsplugin.level";

    /// <summary>The context of the last start.</summary>
    public static IPluginContext? Context { get; private set; }

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddSettings(SettingScopeId.Profile, static registrar =>
        {
            registrar.RegisterGroup("settingsplugin", "Settings Plugin", "The settings of the settings plugin.");
            _ = registrar.RegisterSetting(Setting.I64(LevelKey, "Level", "settingsplugin", 1, 0, 9, "A level."));
        });
    }

    /// <inheritdoc/>
    public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        Context = context;
        return ValueTask.CompletedTask;
    }
}

/// <summary>Declares a profile setting whose key the base uses already, which refuses its commit.</summary>
[PluginEntry("Test.SettingsClash", "Settings Clash Plugin", "Declares ui.theme again.")]
public sealed class SettingsClashPlugin : ITestPlugin
{
    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddSettings(SettingScopeId.Profile, static registrar =>
        {
            registrar.RegisterGroup("settingsclash", "Settings Clash", "A clash.");
            _ = registrar.RegisterSetting(Setting.Bool("ui.theme", "Theme", "settingsclash", false, "A clash."));
        });
    }
}

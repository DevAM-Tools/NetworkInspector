// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// The trust-boundary limits of the plugin system: how much plugin metadata the scan reads before acceptance, and how
/// long
/// one plugin call, start, or stop may take, and how many timed-out calls of one plugin may still run. Immutable static
/// data; thread-safe. Every application registers them as settings with <see cref="Register"/> and passes their live
/// holders to the loader, the lifecycle, and its <see cref="PluginCalls"/>.
/// </summary>
/// <remarks>
/// Policy: <c>custom_instructions.md</c> § Trust-boundary limits (secure by default, sized for 8 processors and 16 GB,
/// <c>off</c> allowed, seven texts). Register: listed here and in the limits register of each application.
/// </remarks>
public static class PluginLimits
{
    /// <summary>Group of the plugin settings; the same group as <c>plugins.paths</c>.</summary>
    public const string Group = PluginPathsSetting.GroupName;

    /// <summary>The largest identity attribute, version text, or embedded license inventory read from one plugin
    /// file.</summary>
    /// <remarks>
    /// Threat: a hostile file in a plugin folder makes every start read a huge block before anybody accepted it.
    /// Configurable:
    /// end user, application settings. Posture: secure by default — the files are untrusted until accepted. Value: 4
    /// MiB,
    /// more than 10 times a plugin with 40 private packages and their license texts; range 64 KiB to 1 GiB; <c>off</c>
    /// reads any size. A hit fails that plugin's row with the hit sentence; nothing is cut.
    /// </remarks>
    public static LimitDefinition MetadataSize { get; } = new(
        "plugins.metadataSize",
        LimitUnits.Bytes,
        defaultValue: 4L << 20,
        minimum: 64L << 10,
        maximum: 1L << 30,
        new LimitTexts(
            Title: "Largest plugin metadata",
            Description: "The largest identity, version text, or embedded license inventory of one plugin file that is read before the licenses are accepted.",
            Reason: "Plugin files are read before anybody accepted them, so a hostile file could make every start read a huge block into memory.",
            Benefit: "An oversized plugin file is listed as failed with a clear sentence and the application starts normally.",
            SmallerValues: "Plugins with larger metadata are refused: 64 KiB refuses a plugin whose license inventory is 100 KiB.",
            LargerValues: "More memory is used per plugin file while scanning: 64 MiB lets a 50 MiB inventory load.",
            OffEffect: "A hostile plugin file in a configured folder can make every start read gigabytes into memory."));

    /// <summary>The longest construction or configure call of one plugin.</summary>
    /// <remarks>
    /// Threat: a plugin that hangs in its constructor or <c>Configure</c> blocks every other plugin and the application
    /// start. Configurable: end user. Posture: secure by default. Value: 120 s (a slow plugin on a slow machine); range
    /// 1 s
    /// to 24 h; <c>off</c> waits without end. A hit fails the plugin with the hit sentence; its call is abandoned.
    /// </remarks>
    public static LimitDefinition CallTimeout { get; } = new(
        "plugins.callTimeout", LimitUnits.Duration, defaultValue: 120_000, minimum: 1_000, maximum: 86_400_000,
        new LimitTexts(
            Title: "Plugin call time limit",
            Description: "The longest time one plugin may take to be created or to declare its contributions.",
            Reason: "A plugin that hangs while it is set up would otherwise block every other plugin and the start of the application.",
            Benefit: "A hanging plugin is listed as failed and the other plugins load.",
            SmallerValues: "Slow plugins fail sooner: 5 s fails a plugin that needs 8 s to read its data while it is set up.",
            LargerValues: "A hanging plugin delays the start longer: 10 min waits ten minutes before the plugin is failed.",
            OffEffect: "A plugin that hangs while it is set up blocks the start of the application without end."));

    /// <summary>The longest start of one plugin.</summary>
    /// <remarks>Threat: a hanging start blocks the start. Posture, range, and hit as <see cref="CallTimeout"/>; value
    /// 120 s.</remarks>
    public static LimitDefinition StartTimeout { get; } = new(
        "plugins.startTimeout", LimitUnits.Duration, defaultValue: 120_000, minimum: 1_000, maximum: 86_400_000,
        new LimitTexts(
            Title: "Plugin start time limit",
            Description: "The longest time one plugin may take to start.",
            Reason: "A plugin that hangs while it starts would otherwise block the start of the application.",
            Benefit: "A plugin that does not start in time is listed as failed and the others start.",
            SmallerValues: "Slow plugins fail sooner: 5 s fails a plugin that opens a slow network share for 8 s.",
            LargerValues: "A hanging start delays the application longer: 10 min waits ten minutes per hanging plugin.",
            OffEffect: "A plugin that hangs while it starts blocks the application without end."));

    /// <summary>The longest stop of one plugin.</summary>
    /// <remarks>Threat: a hanging stop keeps the process from ending. Value 60 s; range 1 s to 24 h; a hit logs and
    /// moves on.</remarks>
    public static LimitDefinition StopTimeout { get; } = new(
        "plugins.stopTimeout", LimitUnits.Duration, defaultValue: 60_000, minimum: 1_000, maximum: 86_400_000,
        new LimitTexts(
            Title: "Plugin stop time limit",
            Description: "The longest time one plugin may take to stop when the application exits.",
            Reason: "A plugin that hangs while it stops would otherwise keep the application from ending.",
            Benefit: "The application ends even when a plugin hangs; the hang is logged.",
            SmallerValues: "Slow stops are cut sooner: 2 s leaves a plugin that flushes 5 s of data unfinished.",
            LargerValues: "A hanging stop delays the exit longer: 10 min waits ten minutes per hanging plugin.",
            OffEffect: "A plugin that hangs while it stops keeps the application from ending."));

    /// <summary>The most calls of one plugin that may still run after their time limit.</summary>
    /// <remarks>
    /// Threat: a plugin that hangs on every call keeps one pool thread per call, without end, until the process has no
    /// thread
    /// left for anything else. Configurable: end user. Posture: secure by default. Value: 8, more than a plugin that
    /// hangs by
    /// accident once or twice needs and fewer than the pool can spare; range 1 to 1,000; <c>off</c> counts without
    /// refusing.
    /// A hit refuses the plugin's next call at once and marks the plugin failed
    /// (<see cref="PluginCalls.PluginFaulted"/>).
    /// </remarks>
    public static LimitDefinition AbandonedCalls { get; } = new(
        "plugins.abandonedCalls", LimitUnits.Count, defaultValue: 8, minimum: 1, maximum: 1_000,
        new LimitTexts(
            Title: "Stuck plugin calls allowed",
            Description: "The most calls of one plugin that may still be running after their time limit; a plugin that reaches it is listed as failed and gets no more calls.",
            Reason: "A call that does not end cannot be stopped and keeps a thread busy, so a plugin that hangs on every call would use up the threads of the application.",
            Benefit: "A plugin that keeps hanging is failed and its contributions are disabled, while the application and the other plugins keep working.",
            SmallerValues: "A plugin is failed sooner: 1 fails a plugin at its second call after one call hung.",
            LargerValues: "A hanging plugin keeps more threads busy before it is failed: 1000 lets one plugin hold 1000 threads.",
            OffEffect: "A plugin that hangs on every call keeps one more thread busy each time, without end, until the application has no threads left."));

    /// <summary>Every plugin limit (metadata size, call, start, and stop time, abandoned calls), for the catalog check
    /// and the register.</summary>
    public static IReadOnlyList<LimitDefinition> All { get; } = [MetadataSize, CallTimeout, StartTimeout, StopTimeout,
        AbandonedCalls];

    /// <summary>The wait a live time limit allows now.</summary>
    /// <param name="limit">A live holder of a <see cref="LimitUnits.Duration"/> limit.</param>
    /// <returns><see cref="Timeout.InfiniteTimeSpan"/> when off, else the value in milliseconds.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limit"/> is <see langword="null"/>.</exception>
    public static TimeSpan TimeoutOf(Limit limit)
    {
        ArgumentNullException.ThrowIfNull(limit);

        // One read per decision; off is long.MaxValue, which TimeSpan cannot hold, so it becomes the infinite wait.
        long ceiling = limit.Ceiling;
        return ceiling == long.MaxValue
            ? Timeout.InfiniteTimeSpan
            : TimeSpan.FromMilliseconds(ceiling);
    }

    /// <summary>Registers the group <c>plugins</c> and the five limits as settings; repeated calls do
    /// nothing.</summary>
    /// <param name="applicationSettings">The application settings manager; call from one thread per manager.</param>
    /// <exception cref="ArgumentNullException"><paramref name="applicationSettings"/> is
    /// <see langword="null"/>.</exception>
    public static void Register(SettingsManager applicationSettings)
    {
        ArgumentNullException.ThrowIfNull(applicationSettings);
        PluginSettingsGroup.EnsureRegistered(applicationSettings);

        // Check then register per limit (same pattern as PluginPathsSetting): the application, the registry probe, and
        // tests
        // all call this. Activation Immediate: every read goes through the live holder.
        foreach (LimitDefinition definition in All)
        {
            if (applicationSettings.GetSetting(definition.Key) is null)
            {
                applicationSettings.RegisterSetting(Setting.FromLimit(definition));
            }
        }
    }
}

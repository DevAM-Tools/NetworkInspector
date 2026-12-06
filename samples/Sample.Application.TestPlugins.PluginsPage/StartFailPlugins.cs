// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins.PluginsPage;

/// <summary>A test plugin whose start throws <c>missing setting x</c>: the Plugins page shows it <c>failed</c> with
/// that reason as a line
/// of its own.</summary>
/// <remarks>
/// It contributes nothing, so its entry is about the failure alone. Sync: PluginsPageTests (the UI name and the
/// message).
/// </remarks>
[PluginEntry("testplugins.pluginspage.startfail", "Start Fail Plugin", "Its start throws missing setting x, so the Plugins page shows it failed.")]
public sealed class StartFailPlugin : ISamplePlugin
{
    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder) => ArgumentNullException.ThrowIfNull(builder);

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">Always, on purpose: <c>missing setting x</c>.</exception>
    public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("missing setting x");
}

/// <summary>A test plugin whose start throws <c>cannot open</c> followed by the full path of its own file: the copied
/// program
/// information of About must keep the reason but none of the path's folders.</summary>
/// <remarks>
/// It contributes nothing, so its entry is about the failure alone. Sync: AboutPageTests (the UI name,
/// <see cref="Reason"/>).
/// </remarks>
[PluginEntry("testplugins.pluginspage.pathreason", "Path Reason Plugin", "Its start throws a reason that names the plugin's own file path.")]
public sealed class PathReasonPlugin : ISamplePlugin
{
    /// <summary>The words of the reason before the path.</summary>
    public const string Reason = "cannot open ";

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder) => ArgumentNullException.ThrowIfNull(builder);

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">Always, on purpose: <see cref="Reason"/> and the full path of this
    /// plugin's file.</exception>
    public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken) =>
        throw new InvalidOperationException(Reason + typeof(PathReasonPlugin).Assembly.Location);
}

/// <summary>A test plugin whose start throws with a message of 2,000 characters: the Plugins page cuts the reason to
/// one line and
/// keeps the full text in the expanded entry.</summary>
/// <remarks>Sync: PluginsPageTests (the UI name and <see cref="Message"/>).</remarks>
[PluginEntry("testplugins.pluginspage.longreason", "Long Reason Plugin", "Its start throws a message of 2,000 characters.")]
public sealed class LongReasonPlugin : ISamplePlugin
{
    /// <summary>The message the start throws: <c>long reason:</c> and letters, 2,000 characters in all.</summary>
    public static string Message { get; } = "long reason: " + new string('r', 1_987);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder) => ArgumentNullException.ThrowIfNull(builder);

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">Always, on purpose, with <see cref="Message"/>.</exception>
    public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken) =>
        throw new InvalidOperationException(Message);
}

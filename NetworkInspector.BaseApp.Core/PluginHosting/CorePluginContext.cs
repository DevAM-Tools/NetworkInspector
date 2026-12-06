// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.PluginHosting;

/// <summary>
/// What one started plugin gets from the base: its log (the message hub with source <c>plugin {UiName}</c>), its data
/// folder, the
/// application settings, the settings of the active profile (live across switches), the applied-settings event (every
/// handler runs
/// through the containment), and a token cancelled at shutdown. One per plugin, shared by start and stop.
/// </summary>
/// <remarks>Thread safety: the members are thread-safe without a lock: the subscription list is an array replaced by
/// compare-exchange, and the lazy data folder is published by compare-exchange (two first readers create the same
/// folder).</remarks>
/// <seealso cref="PluginContainment"/>
internal sealed class CorePluginContext : IPluginContext, IDisposable
{
    #region State

    /// <summary>The unique plugin name (the containment key).</summary>
    private readonly string _PluginName;

    /// <summary>The settings root.</summary>
    private readonly string _SettingsFolder;

    /// <summary>The settings service whose <see cref="SettingsService.Applied"/> the event adapts.</summary>
    private readonly SettingsService _Settings;

    /// <summary>The profiles; the profile view is read at each access.</summary>
    private readonly ProfileService _Profiles;

    /// <summary>The containment every plugin handler runs through.</summary>
    private readonly PluginContainment _Containment;

    /// <summary>Where the data folder problems are reported.</summary>
    private readonly IMessageSink _Messages;

    /// <summary>The plugin's handlers and their wrappers; replaced as a whole by compare-exchange (subscriptions are
    /// rare).</summary>
    private Subscription[] _Subscriptions = [];

    /// <summary>Cancelled at shutdown, before the plugin's stop.</summary>
    private readonly CancellationTokenSource _Stopping = new();

    /// <summary>The data folder once created.</summary>
    private string? _DataDirectory;

    /// <summary>Creates the context of one plugin.</summary>
    /// <param name="pluginName">The unique plugin name.</param>
    /// <param name="uiName">The display name, for the log source.</param>
    /// <param name="settingsFolder">The settings root.</param>
    /// <param name="applicationSettings">The application settings manager.</param>
    /// <param name="settings">The settings service.</param>
    /// <param name="profiles">The profiles.</param>
    /// <param name="containment">The containment.</param>
    /// <param name="messages">The message hub.</param>
    internal CorePluginContext(string pluginName, string uiName, string settingsFolder,
        SettingsManager applicationSettings, SettingsService settings,
        ProfileService profiles, PluginContainment containment, IMessageSink messages)
    {
        _PluginName = pluginName;
        _SettingsFolder = settingsFolder;
        _Settings = settings;
        _Profiles = profiles;
        _Containment = containment;
        _Messages = messages;
        ApplicationSettings = applicationSettings.AsReadOnlyView();
        Log = new HubLog(messages, Invariant($"plugin {uiName}"));
    }

    #endregion

    #region IPluginContext

    /// <inheritdoc/>
    public string PluginName => _PluginName;

    /// <inheritdoc/>
    public IPluginLog Log { get; }

    /// <inheritdoc/>
    /// <remarks>Created on first read as <c>{settings}/plugins-data/{storage name}</c>; a mapped storage name writes
    /// its name file
    /// (a problem there is one Warning, the folder is still usable).</remarks>
    public string DataDirectory
    {
        get
        {
            string? known = Volatile.Read(ref _DataDirectory);
            if (known is not null)
            {
                return known;
            }

            // File work outside the lock; two first readers create the same folder, which is idempotent.
            string parent = Path.Combine(_SettingsFolder, BaseFolders.PluginsData);
            string storageName = StorageNames.ToStorageName(_PluginName);
            string folder = Path.Combine(parent, storageName);
            _ = Directory.CreateDirectory(folder);
            if (StorageNames.IsMapped(storageName) && !StorageNames.TryWriteNameFile(parent, _PluginName,
                out string? problem))
            {
                _Messages.Emit(MessageType.Warning, "plugins", Invariant($"The name file of the data folder {folder} cannot be written: {problem}"));
            }

            string? earlier = Interlocked.CompareExchange(ref _DataDirectory, folder, null);
            if (earlier is not null)
            {
                return earlier;
            }

            return folder;
        }
    }

    /// <inheritdoc/>
    public ReadOnlySettingsManagerView ApplicationSettings { get; }

    /// <inheritdoc/>
    /// <remarks>Read at each access, so a plugin that keeps the context sees the profile that is active now.</remarks>
    public ReadOnlySettingsManagerView ProfileSettings => _Profiles.Current.Manager.AsReadOnlyView();

    /// <inheritdoc/>
    public CancellationToken Stopping => _Stopping.Token;

    /// <inheritdoc/>
    /// <remarks>Each handler is wrapped once: the wrapper hands the call to the containment and returns at once, so the
    /// thread that
    /// applied the settings never waits for a plugin. Why fire and forget: the bounded call reports a throw or a
    /// timeout itself (one
    /// Error per contributor, a counted fault, the abandoned-call accounting) and no caller needs the outcome.
    /// Rejected: invoking
    /// inline (a hang would stop settings changes for everybody). Order between plugins is not defined and a handler
    /// may run after
    /// the apply returned; the arguments are immutable. A disabled plugin's handlers are not called.</remarks>
    public event EventHandler<SettingsAppliedEventArgs>? SettingsApplied
    {
        add
        {
            if (value is null)
            {
                return;
            }

            EventHandler<SettingsAppliedEventArgs> handler = value;
            string pluginName = _PluginName;
            PluginContainment containment = _Containment;
            EventHandler<SettingsAppliedEventArgs> wrapper = (sender, args) =>
            {
                // A disabled plugin's handlers are not called; the bounded call reports its own faults.
                if (!containment.IsDisabled(pluginName, out _))
                {
                    _ = containment.RunAsync(pluginName, "settings applied handler", () =>
                    {
                        handler(sender, args);
                        return true;
                    }).AsTask();
                }
            };
            while (true)
            {
                Subscription[] current = Volatile.Read(ref _Subscriptions);
                Subscription[] next = [.. current, new Subscription(handler, wrapper)];
                if (ReferenceEquals(Interlocked.CompareExchange(ref _Subscriptions, next, current), current))
                {
                    break;
                }
            }

            _Settings.Applied += wrapper;
        }

        remove
        {
            if (value is null)
            {
                return;
            }

            // The last subscription of the handler goes, as with a plain event.
            while (true)
            {
                Subscription[] current = Volatile.Read(ref _Subscriptions);
                int index = Array.FindLastIndex(current, subscription => subscription.Handler == value);
                if (index < 0)
                {
                    return;
                }

                Subscription[] next = [.. current[..index], .. current[(index + 1)..]];
                if (ReferenceEquals(Interlocked.CompareExchange(ref _Subscriptions, next, current), current))
                {
                    _Settings.Applied -= current[index].Wrapper;
                    return;
                }
            }
        }
    }

    #endregion

    #region Shutdown

    /// <summary>Cancels <see cref="Stopping"/> once; a plugin callback registered on the token that throws is
    /// reported.</summary>
    internal void SignalStopping()
    {
        try
        {
            _Stopping.Cancel();
        }
        catch (AggregateException exception)
        {
            _Messages.Emit(MessageType.Error, Log is HubLog log ? log.Source : "plugins",
                Invariant($"A stopping callback failed: {SafeExceptionText.Message(exception)}"), exception);
        }
    }

    /// <summary>Removes every wrapper from the settings service and releases the token source.</summary>
    public void Dispose()
    {
        Subscription[] subscriptions = Interlocked.Exchange(ref _Subscriptions, []);
        foreach (Subscription subscription in subscriptions)
        {
            _Settings.Applied -= subscription.Wrapper;
        }

        _Stopping.Dispose();
    }

    #endregion

    #region Nested types

    /// <summary>One subscription of the plugin: its handler and the wrapper subscribed to the settings
    /// service.</summary>
    /// <param name="Handler">The plugin's handler.</param>
    /// <param name="Wrapper">The wrapper that runs it through the containment.</param>
    private sealed record Subscription(EventHandler<SettingsAppliedEventArgs> Handler,
        EventHandler<SettingsAppliedEventArgs> Wrapper);

    /// <summary>The plugin log on the message hub. Thread-safe: the hub is.</summary>
    /// <param name="messages">The hub.</param>
    /// <param name="source">The source <c>plugin {UiName}</c>.</param>
    private sealed class HubLog(IMessageSink messages, string source) : IPluginLog
    {
        /// <summary>The message source.</summary>
        internal string Source => source;

        /// <inheritdoc/>
        public void Info(string text) => messages.Emit(MessageType.Info, source, text);

        /// <inheritdoc/>
        public void Warning(string text) => messages.Emit(MessageType.Warning, source, text);

        /// <inheritdoc/>
        public void Error(string text, Exception? exception = null) => messages.Emit(MessageType.Error, source, text,
            exception);
    }

    #endregion
}

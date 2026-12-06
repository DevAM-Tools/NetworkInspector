// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Abstractions;

/// <summary>
/// What a started plugin gets from the application; an application may pass a context that derives from this interface.
/// Thread safety: members are thread-safe; events are raised on one application thread and a throwing handler becomes
/// one
/// error log entry instead of an exception for the raising caller.
/// </summary>
public interface IPluginContext
{
    /// <summary>Name of the plugin this context belongs to.</summary>
    string PluginName { get; }

    /// <summary>Log of the plugin.</summary>
    IPluginLog Log { get; }

    /// <summary>
    /// Existing folder <c>&lt;settings base&gt;/plugins-data/&lt;storage name&gt;/</c> for the plugin's own files, when
    /// it could be
    /// created. Every application that uses the same settings base gives the plugin the same folder.
    /// </summary>
    /// <exception cref="System.IO.IOException">The folder could not be created; reading the property reports why. The
    /// application keeps
    /// running and only the plugin that needs the folder fails (usually its
    /// <see cref="IPluginModule.StartAsync"/>).</exception>
    string DataDirectory { get; }

    /// <summary>Application settings, including the plugin's own application-scope settings.</summary>
    ReadOnlySettingsManagerView ApplicationSettings { get; }

    /// <summary>Settings of the active profile.</summary>
    ReadOnlySettingsManagerView ProfileSettings { get; }

    /// <summary>
    /// Raised after application- or profile-scope settings were applied; the arguments
    /// (<see cref="SettingsAppliedEventArgs"/> of the
    /// settings library) name the changed settings.
    /// </summary>
    event EventHandler<SettingsAppliedEventArgs>? SettingsApplied;

    /// <summary>Cancelled when the shutdown starts, before <see cref="IPluginModule.StopAsync"/> is called.</summary>
    CancellationToken Stopping { get; }
}

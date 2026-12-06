// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// A test plugin instance that names the plugin it stands for. A plugin's identity is the
/// <see cref="PluginEntryAttribute"/>
/// of its entry type, which an instance created by a test does not have; <see cref="InstanceBridge"/> reads this name
/// to
/// compile the forwarding entry type that carries the attribute.
/// </summary>
internal interface INamedTestPlugin : IPlugin
{
    /// <summary>The plugin name the forwarding entry type declares; distinct among the instances of one load.</summary>
    string Name { get; }
}

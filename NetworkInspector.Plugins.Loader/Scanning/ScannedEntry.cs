// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>One entry candidate of a plugin file as read from metadata. Immutable.</summary>
/// <param name="TypeName">The full type name, with <c>+</c> for nested types.</param>
/// <param name="DeclarationProblem">Why the type cannot be an entry type (not public, generic); <see langword="null"/>
/// when it can.</param>
/// <param name="HasEntry">Whether the type carries the abstractions' <c>[PluginEntry]</c> (a look-alike of the plugin
/// never counts).</param>
/// <param name="EntryProblem">Why the <c>[PluginEntry]</c> arguments cannot be used (<c>size:{n}</c> marker over the
/// ceiling, or an unreadable blob).</param>
/// <param name="Name">The declared name; <see langword="null"/> when absent or unreadable.</param>
/// <param name="UiName">The declared UI name.</param>
/// <param name="Description">The declared description.</param>
/// <param name="HostMinimum">The declared host minimum; <see langword="null"/> without
/// <c>[PluginRequiresHost]</c>.</param>
/// <param name="HostMaximumExclusive">The declared host maximum (exclusive), or <see langword="null"/>.</param>
/// <param name="HostProblem">Why the <c>[PluginRequiresHost]</c> arguments cannot be used (<c>size:{n}</c> marker or
/// unreadable).</param>
/// <param name="EntryBlobSize">Byte length of the <c>[PluginEntry]</c> blob; -1 without the attribute.</param>
/// <param name="HostBlobSize">Byte length of the <c>[PluginRequiresHost]</c> blob; -1 without the attribute.</param>
/// <param name="Interfaces">The interfaces of the type's own interface table that are no generic instances.</param>
/// <param name="KindBuilders">The builder types of every <c>IPluginModule&lt;TBuilder&gt;</c> the type lists.</param>
internal sealed record ScannedEntry(string TypeName, string? DeclarationProblem, bool HasEntry, string? EntryProblem,
    string? Name,
    string? UiName, string? Description, string? HostMinimum, string? HostMaximumExclusive, string? HostProblem,
        long EntryBlobSize,
    long HostBlobSize, IReadOnlyList<InterfaceRef> Interfaces, IReadOnlyList<InterfaceRef> KindBuilders);

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>One row of the metadata scan: a plugin, a missing path, or a file that is no plugin assembly.
/// Immutable.</summary>
/// <param name="Identity">What the plugin declares; <see langword="null"/> only for a missing path and a directly named
/// file
/// that is no plugin assembly.</param>
/// <param name="Path">The configured path or the assembly path.</param>
/// <param name="State"><see cref="PluginState.Waiting"/> for an admitted row, else <see cref="PluginState.Skipped"/> or
/// <see cref="PluginState.Failed"/>.</param>
/// <param name="Reason">Why the row is skipped or failed; <see langword="null"/> for an admitted row.</param>
/// <param name="Licenses">The embedded license inventory; <see langword="null"/> when the file has none (license
/// <c>not stated</c>) or it could not be read.</param>
public sealed record ScannedPlugin(PluginIdentity? Identity, string Path, PluginState State, string? Reason,
    LicenseInventory? Licenses);

/// <summary>The result of a metadata scan: the rows in load order and the scan summary. Immutable.</summary>
/// <param name="Plugins">The rows in load order: built-ins, missing paths, then files in ordinal path order and entry
/// types
/// in ordinal type order.</param>
/// <param name="Summary">Counts and time of the scan.</param>
public sealed record PluginScan(IReadOnlyList<ScannedPlugin> Plugins, PrescanSummary Summary)
{
    /// <summary>The license and holder text of a plugin that states no licenses.</summary>
    private const string _NotStated = "not stated";

    /// <summary>The rows the scan admitted (<see cref="PluginState.Waiting"/>), in load order.</summary>
    public IEnumerable<ScannedPlugin> Admitted => Plugins.Where(static plugin => plugin.State == PluginState.Waiting);

    /// <summary>
    /// The licenses a person accepts for the admitted plugins: per admitted row in row order its
    /// <see cref="ScannedPlugin.Licenses"/>
    /// and, when it has none or none of kind <see cref="LicenseEntryKind.Plugin"/>, one synthesized entry with license
    /// and holder
    /// <c>not stated</c>.
    /// </summary>
    /// <returns>The merged inventory; built anew on each call (cost: one merge per admitted row, once per
    /// scan).</returns>
    /// <remarks>
    /// Why the synthesized entry: the license hash must change when an admitted plugin is added; a plugin built without
    /// the
    /// build package has no inventory to change it, so without the entry it would load under an earlier acceptance of
    /// the same
    /// hash and the user would never see it in the list they accept. The row's own <see cref="ScannedPlugin.Licenses"/>
    /// stays
    /// <see langword="null"/>; only the merged set gains the entry.
    /// </remarks>
    public LicenseInventory AdmittedLicenses()
    {
        LicenseInventory merged = LicenseInventory.Empty;
        foreach (ScannedPlugin plugin in Admitted)
        {
            if (plugin.Licenses is not null)
            {
                merged = merged.Merge(plugin.Licenses);
            }

            // A built-in is covered by the application's own inventory, which its assembly shares; it adds no
            // synthesized entry.
            if (plugin.Identity is { BuiltIn: false } && !_HasPluginEntry(plugin.Licenses))
            {
                LicenseEntry synthesized = new(LicenseEntryKind.Plugin, plugin.Identity.Name, plugin.Identity.Version,
                    _NotStated, _NotStated,
                    "The plugin states no licenses.", null, null);
                merged = merged.Merge(new LicenseInventory([synthesized]));
            }
        }

        return merged;
    }

    /// <summary>Whether an inventory holds an entry of kind <see cref="LicenseEntryKind.Plugin"/>.</summary>
    /// <param name="licenses">The inventory, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool _HasPluginEntry(LicenseInventory? licenses)
    {
        if (licenses is null)
        {
            return false;
        }

        foreach (LicenseEntry entry in licenses.Entries)
        {
            if (entry.Kind == LicenseEntryKind.Plugin)
            {
                return true;
            }
        }

        return false;
    }
}

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// Decides which candidates of a scan may load: first by host requirement, then one plugin per name (ignoring case).
/// A built-in plugin always wins against a file of its name; among files the highest semantic version wins (SemVer
/// precedence: higher major, then minor, then patch, a pre-release below its release); equal versions keep the first
/// in load order (path, then entry type name). Every other candidate becomes <c>Skipped</c> with a reason that names
/// the winner. Rows that are not candidates (failed, skipped earlier) pass through unchanged and never win or lose a
/// name.
/// Pure, no I/O; runs once per scan on the scanning thread, so allocation is acceptable; stateless and thread-safe.
/// </summary>
internal static class PluginSelection
{
    /// <summary>Applies the selection; the result has the rows of <paramref name="rows"/> in the same order.</summary>
    /// <param name="rows">The scan rows in load order.</param>
    /// <param name="hostVersion">The application's version.</param>
    /// <param name="hostName">The application's UI name, for the reasons.</param>
    /// <returns>The rows; a candidate that loses is a copy with <see cref="PluginState.Skipped"/> and its
    /// reason.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rows"/> or <paramref name="hostName"/> is
    /// null.</exception>
    internal static IReadOnlyList<ScannedPlugin> Apply(IReadOnlyList<ScanRow> rows, SemanticVersion hostVersion,
        string hostName)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(hostName);
        ScannedPlugin[] result = new ScannedPlugin[rows.Count];

        // 1. Host requirement first: a plugin the host cannot run must not win a name (the 2.1.0 that needs a newer
        // host
        //    must not hide a 2.0.0 that fits), and its row says why it was not loaded.
        List<int> fitting = [];
        for (int index = 0; index < rows.Count; index++)
        {
            ScanRow row = rows[index];
            result[index] = row.Row;
            if (row.Candidate is not { } candidate)
            {
                continue;
            }

            if (candidate.Requirement is { } requirement && !requirement.Fits(hostVersion))
            {
                result[index] = row.Row with { State = PluginState.Skipped, Reason = requirement.Describe(hostName,
                    hostVersion) };
            }
            else
            {
                fitting.Add(index);
            }
        }

        // 2. Group by name, ignoring case; the group order is the order of the first member, so reasons are
        // deterministic.
        //    Non-null identity: a candidate always carries one (the scanner builds it from a valid [PluginEntry]).
        Dictionary<string, List<int>> groups = new(StringComparer.OrdinalIgnoreCase);
        foreach (int index in fitting)
        {
            string name = rows[index].Row.Identity!.Name;
            if (!groups.TryGetValue(name, out List<int>? members))
            {
                members = [];
                groups.Add(name, members);
            }

            members.Add(index);
        }

        foreach (List<int> members in groups.Values)
        {
            _Decide(rows, members, result);
        }

        return result;
    }

    /// <summary>Decides one name group: built-ins first, then the highest version, ties to the first row.</summary>
    /// <param name="rows">The scan rows.</param>
    /// <param name="members">Row indexes of one name, in row order; all are candidates that fit the host.</param>
    /// <param name="result">The result rows; losers are replaced.</param>
    private static void _Decide(IReadOnlyList<ScanRow> rows, List<int> members, ScannedPlugin[] result)
    {
        // A built-in beats every file of its name, whatever the versions: an external file must not replace a plugin
        // the
        // application ships (a hostile or merely newer copy in a plugin folder would otherwise take over the built-in's
        // settings and data folder). Several built-ins of one name compete among themselves by version.
        bool hasBuiltIn = members.Exists(index => rows[index].Row.Identity!.BuiltIn);
        List<int> contenders = hasBuiltIn
            ? members.FindAll(index => rows[index].Row.Identity!.BuiltIn)
            : members;
        if (hasBuiltIn)
        {
            foreach (int index in members)
            {
                if (!rows[index].Row.Identity!.BuiltIn)
                {
                    result[index] = rows[index].Row with { State = PluginState.Skipped, Reason = "a built-in plugin has this name" };
                }
            }
        }

        // The highest version wins; a tie keeps the earliest in load order (the list is in row order, and a later row
        // replaces the winner only when strictly greater).
        int winner = contenders[0];
        foreach (int index in contenders)
        {
            if (rows[index].Candidate!.Version > rows[winner].Candidate!.Version)
            {
                winner = index;
            }
        }

        ScannedPlugin winning = rows[winner].Row;
        SemanticVersion winningVersion = rows[winner].Candidate!.Version;
        foreach (int index in contenders)
        {
            if (index == winner)
            {
                continue;
            }

            string reason = rows[index].Candidate!.Version.CompareTo(winningVersion) == 0
                ? Invariant($"the same version was found first at {winning.Path}")
                : Invariant($"superseded by {winning.Identity!.Name} {winningVersion} at {winning.Path}");
            result[index] = rows[index].Row with { State = PluginState.Skipped, Reason = reason };
        }
    }
}

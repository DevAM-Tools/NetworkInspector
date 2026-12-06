// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Registry;

/// <summary>The contribution kinds Network Inspector records, in the order <c>ni plugins list</c> prints them.
/// Immutable.</summary>
public static class NetworkInspectorContributionKinds
{
    /// <summary>A protocol registered in the stack.</summary>
    public static ContributionKind Protocol { get; } = new("Protocol");

    /// <summary>A heuristic parser.</summary>
    public static ContributionKind Heuristic { get; } = new("Heuristic");

    /// <summary>A post-parser.</summary>
    public static ContributionKind PostParser { get; } = new("PostParser");

    /// <summary>A stream reassembly configuration.</summary>
    public static ContributionKind Reassembly { get; } = new("Reassembly");

    /// <summary>A plugin or protocol setting.</summary>
    public static ContributionKind Setting { get; } = new("Setting");

    /// <summary>A source kind.</summary>
    public static ContributionKind Source { get; } = new("Source");

    /// <summary>An export format.</summary>
    public static ContributionKind Exporter { get; } = new("Exporter");

    /// <summary>All kinds in print order.</summary>
    public static IReadOnlyList<ContributionKind> All { get; } = [Protocol, Heuristic, PostParser, Reassembly, Setting,
        Source, Exporter];
}

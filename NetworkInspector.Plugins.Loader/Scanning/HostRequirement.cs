// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// The host versions a plugin works with: <see cref="Minimum"/> up to, not including, <see cref="MaximumExclusive"/>.
/// Compared by SemVer precedence, so a pre-release host (<c>2.0.0-beta.1</c>) is below the release it precedes; there
/// is
/// no special pre-release rule. Immutable; thread-safe. The one home of the host-fit rule.
/// </summary>
/// <param name="Minimum">The oldest host version the plugin works with.</param>
/// <param name="MaximumExclusive">The first host version the plugin no longer works with, or
/// <see langword="null"/>.</param>
internal readonly record struct HostRequirement(SemanticVersion Minimum, SemanticVersion? MaximumExclusive)
{
    /// <summary>Whether <paramref name="host"/> satisfies the requirement.</summary>
    /// <param name="host">The application's version.</param>
    /// <returns><see langword="true"/> when the host is at least the minimum and below the maximum.</returns>
    internal bool Fits(SemanticVersion host) => host >= Minimum && (MaximumExclusive is not { } maximum || host
        < maximum);

    /// <summary>The text of the Plugins page: <c>2.0.0 ≤ host &lt; 3.0.0</c>, or <c>2.0.0 ≤ host</c> without a
    /// maximum.</summary>
    /// <returns>The text.</returns>
    public override string ToString() => MaximumExclusive is { } maximum
        ? Invariant($"{Minimum} ≤ host < {maximum}")
        : Invariant($"{Minimum} ≤ host");

    /// <summary>The skip reason of a host that does not fit; the host below the minimum is named first.</summary>
    /// <param name="hostName">The application's UI name.</param>
    /// <param name="host">The application's version.</param>
    /// <returns>
    /// <c>needs Sample Application 2.0.0 or newer, this is 1.4.0</c> (below the minimum; with a maximum the text goes
    /// on
    /// <c> and older than 3.0.0</c>), or <c>needs Sample Application older than 3.0.0, this is 3.1.0</c> (not below the
    /// maximum).
    /// </returns>
    internal string Describe(string hostName, SemanticVersion host)
    {
        if (host >= Minimum)
        {
            return Invariant($"needs {hostName} older than {MaximumExclusive}, this is {host}");
        }

        return MaximumExclusive is { } upper
            ? Invariant($"needs {hostName} {Minimum} or newer and older than {upper}, this is {host}")
            : Invariant($"needs {hostName} {Minimum} or newer, this is {host}");
    }
}

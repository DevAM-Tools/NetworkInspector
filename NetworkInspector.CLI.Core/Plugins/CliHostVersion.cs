// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI;

/// <summary>Reads the version of <c>ni</c> that plugin host requirements are checked against. Stateless;
/// thread-safe.</summary>
internal static class CliHostVersion
{
    /// <summary>The informational version of this assembly without <c>+build</c>, as a semantic version.</summary>
    /// <returns>The version.</returns>
    /// <exception cref="InvalidOperationException">The build produced a version that is not semantic: a defect of the
    /// build, never of input.</exception>
    internal static SemanticVersion Read()
    {
        string? text = typeof(CliEntry).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;
        int plus = text?.IndexOf('+', StringComparison.Ordinal) ?? -1;
        string? version = plus >= 0
            ? text![..plus]
            : text;
        return SemanticVersion.TryParse(version, out SemanticVersion parsed)
            ? parsed
            : throw new InvalidOperationException(Invariant($"The application version '{text}' is not a semantic version."));
    }
}

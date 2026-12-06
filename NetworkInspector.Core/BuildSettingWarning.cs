// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core;

/// <summary>A stored setting was refused during registration. The stack started with the effective fallback
/// value.</summary>
/// <param name="Key">The qualified settings key.</param>
/// <param name="Reason">The registration result that prevented application of the requested value.</param>
/// <param name="Detail">The settings manager's diagnostic or an explanation of the effective fallback.</param>
public sealed record BuildSettingWarning(string Key, SettingLoadResult Reason, string Detail) : BuildDiagnostic
{
    /// <inheritdoc/>
    public override BuildDiagnosticSeverity Severity => BuildDiagnosticSeverity.Warning;

    /// <inheritdoc/>
    public override string Message => Invariant($"{Key}: {Detail}");
}

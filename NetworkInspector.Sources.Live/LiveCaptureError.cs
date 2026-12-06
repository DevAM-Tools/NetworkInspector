// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live;

/// <summary>
/// Describes a structured expected failure from <c>LiveSource.TryListInterfaces</c> or <c>LiveSource.TryOpen</c>.
/// Immutable value type; thread-safe.
/// </summary>
/// <param name="Code">Category of the live capture failure.</param>
/// <param name="Message">Human-readable diagnostic including OS remediation or limit hints where applicable.</param>
/// <seealso cref="LiveCaptureErrorCode"/>
public readonly record struct LiveCaptureError(LiveCaptureErrorCode Code, string Message)
{
    /// <summary>Formats the error as <c>Code: Message</c>.</summary>
    /// <returns>A single diagnostic string combining <see cref="Code"/> and <see cref="Message"/>.</returns>
    public override string ToString() => Invariant($"{Code}: {Message}");
}

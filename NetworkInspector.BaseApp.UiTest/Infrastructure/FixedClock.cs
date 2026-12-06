// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>A clock whose current time is one fixed instant; timers stay real. A journey sets it on the builder of an
/// in-process
/// sample (<c>builder.Time</c>). Immutable.</summary>
/// <param name="instant">The instant.</param>
internal sealed class FixedClock(DateTimeOffset instant) : TimeProvider
{
    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow() => instant.ToUniversalTime();
}

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>The outcome of one bounded call into plugin code. Immutable.</summary>
/// <param name="Succeeded">The call returned in time without an exception.</param>
/// <param name="TimedOut">The wait ended at the limit; the call was abandoned and may still run.</param>
/// <param name="Refused">The call was not started: the plugin already has as many abandoned calls as
/// <c>plugins.abandonedCalls</c> allows.</param>
/// <param name="Reason">The hit sentence when timed out or refused; <c>Type: message</c>
/// (<see cref="PluginFailures.Describe"/>)
/// when it threw; else <see langword="null"/>.</param>
public readonly record struct PluginCallResult(bool Succeeded, bool TimedOut, bool Refused, string? Reason);

/// <summary>The outcome of one bounded call into plugin code that returns a value. Immutable.</summary>
/// <typeparam name="T">The value type.</typeparam>
/// <param name="Succeeded">The call returned in time without an exception.</param>
/// <param name="TimedOut">The wait ended at the limit; the call was abandoned and may still run.</param>
/// <param name="Refused">The call was not started: the plugin's abandoned calls are at the limit.</param>
/// <param name="Value">The returned value when <paramref name="Succeeded"/>; else default.</param>
/// <param name="Reason">The hit sentence when timed out or refused; <c>Type: message</c> when it threw; else
/// <see langword="null"/>.</param>
public readonly record struct PluginCallResult<T>(bool Succeeded, bool TimedOut, bool Refused, T? Value,
    string? Reason);

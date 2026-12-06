// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// The hit sentences of the plugin limits. The loader and the lifecycle know what happened; the application knows how a
/// user changes a limit, so it supplies the change hint. Immutable; thread-safe when the functions are.
/// </summary>
/// <param name="StartTimeout">Sentence for a start that did not finish: plugin name and the limit in effect.</param>
/// <param name="StopTimeout">Sentence for a stop that did not finish.</param>
/// <param name="CallTimeout">Sentence for a construction or configure call that did not finish.</param>
/// <param name="MetadataSize">
/// Sentence for plugin metadata over the limit: file name, the measured size in bytes, and the limit in effect.
/// </param>
/// <param name="AbandonedCalls">
/// Sentence for a refused call: plugin name and the limit in effect (the count that was reached).
/// </param>
public sealed record PluginLimitTexts(Func<string, TimeSpan, string> StartTimeout, Func<string, TimeSpan,
    string> StopTimeout,
    Func<string, TimeSpan, string> CallTimeout, Func<string, long, LimitValue, string> MetadataSize,
    Func<string, LimitValue, string> AbandonedCalls)
{
    /// <summary>Builds the five sentences with the standard event texts and the application's change hint.</summary>
    /// <param name="changeHint">Returns the application's sentence for one limit, ending with a period.</param>
    /// <returns>
    /// The texts; each is
    /// <see cref="LimitMessages.HitMessage(LimitDefinition, string, LimitValue, string)"/>
    /// of its limit.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="changeHint"/> is <see langword="null"/>.</exception>
    public static PluginLimitTexts WithChangeHint(Func<LimitDefinition, string> changeHint)
    {
        ArgumentNullException.ThrowIfNull(changeHint);

        // One event text per limit; the measured value is written in the unit form of its limit
        // (LimitDefinition.Format),
        // as LimitMessages.HitMessage asks. A time limit's effective value is the wait that ended.
        return new PluginLimitTexts(
            (name, wait) => _Time(PluginLimits.StartTimeout, Invariant(
                $"Plugin '{name}' did not start within {_Format(PluginLimits.StartTimeout, wait)}"), wait, changeHint),
            (name, wait) => _Time(PluginLimits.StopTimeout, Invariant(
                $"Plugin '{name}' did not stop within {_Format(PluginLimits.StopTimeout, wait)}"), wait, changeHint),
            (name, wait) => _Time(PluginLimits.CallTimeout, Invariant(
                $"Plugin '{name}' did not finish its call within {_Format(PluginLimits.CallTimeout, wait)}"), wait, changeHint),
            (file, size, effective) => PluginLimits.MetadataSize.HitMessage(
                Invariant($"Plugin file '{file}' holds {PluginLimits.MetadataSize.Format(LimitValue.Of(size))} of metadata"),
                effective, changeHint(PluginLimits.MetadataSize)),
            (name, effective) => PluginLimits.AbandonedCalls.HitMessage(
                Invariant($"Plugin '{name}' has {PluginLimits.AbandonedCalls.Format(effective)} calls that did not return and are still running, so its calls are refused"),
                effective, changeHint(PluginLimits.AbandonedCalls)));
    }

    /// <summary>The hit sentence of a time limit.</summary>
    /// <param name="definition">The time limit.</param>
    /// <param name="eventText">What happened.</param>
    /// <param name="wait">The wait that ended; finite (an infinite wait never ends in a hit).</param>
    /// <param name="changeHint">The application's change hint.</param>
    private static string _Time(LimitDefinition definition, string eventText, TimeSpan wait, Func<LimitDefinition,
        string> changeHint) =>
        definition.HitMessage(eventText, LimitValue.Of((long)wait.TotalMilliseconds), changeHint(definition));

    /// <summary>A wait in the unit form of the limit (<c>2 min</c>).</summary>
    /// <param name="definition">The time limit.</param>
    /// <param name="wait">The finite wait.</param>
    private static string _Format(LimitDefinition definition, TimeSpan wait) =>
        definition.Format(LimitValue.Of((long)wait.TotalMilliseconds));
}

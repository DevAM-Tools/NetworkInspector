// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Plugin;

/// <summary>The trust-boundary limits of the sample plugin: one declaration per limit, registered as application
/// settings by the
/// plugin (<see cref="SamplePlugin.Configure"/>) and read through their live holders. Immutable static data;
/// thread-safe.</summary>
/// <remarks>Every limit has a finite default for the reference machine (8 logical processors, 16 GB), a hard range,
/// <c>off</c>
/// allowed, and seven texts. The end user changes it on the Settings page (Limits, part Sample plugin), with the
/// command
/// <c>settings.set</c>, or for one run with <c>--set</c>.</remarks>
public static class SamplePluginLimits
{
    /// <summary>The longest text <c>sampleplugin.emit</c> accepts, in characters.</summary>
    /// <remarks>Threat: an agent sends a huge text that becomes one message, which the Messages page, the log, and
    /// every agent that
    /// reads the messages then carry. Value: 1,000 characters, 1 to 1,000,000, off allowed. Configurable by the end
    /// user (Settings
    /// page, settings.set, --set). Secure by default: the text comes from agents and other clients. A hit refuses the
    /// command with
    /// <c>LimitExceeded</c> and the hit sentence; nothing is emitted, nothing is cut.</remarks>
    public static LimitDefinition EmitTextSize { get; } = new("sampleplugin.emitTextSize", LimitUnits.Count, 1_000, 1, 1_000_000,
        new LimitTexts(
            Title: "Longest emitted text",
            Description: "The most characters the text of one sampleplugin.emit command may have.",
            Reason: "An agent could send a huge text, and every message list, log file, and agent read would carry it.",
            Benefit: "An oversized text is refused with a clear answer before it becomes a message.",
            SmallerValues: "At 20 a text of 21 characters is refused, so most sentences no longer fit.",
            LargerValues: "At 100,000 one command can put a message of 100,000 characters on the Messages page.",
            OffEffect: "Texts of any length become messages, bounded only by the message and command size limits."));

    /// <summary>Every limit of the sample plugin, in registration order.</summary>
    public static IReadOnlyList<LimitDefinition> All { get; } = [EmitTextSize];
}

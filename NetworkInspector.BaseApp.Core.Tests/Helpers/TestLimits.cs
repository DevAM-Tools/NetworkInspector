// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Helpers;

/// <summary>Live limit holders for tests: a writer per definition, set by text. Stateless; thread-safe.</summary>
internal static class TestLimits
{
    /// <summary>A writer of <paramref name="definition"/> at its default, or at <paramref name="text"/>.</summary>
    /// <param name="definition">The limit.</param>
    /// <param name="text">A value text (<c>10</c>, <c>64 KiB</c>, <c>off</c>), or <see langword="null"/> for the
    /// default.</param>
    /// <returns>The writer; its <see cref="LimitWriter.Limit"/> is the live holder.</returns>
    internal static LimitWriter Writer(LimitDefinition definition, string? text = null)
    {
        LimitWriter writer = new(definition);
        if (text is not null)
        {
            Set(writer, text);
        }

        return writer;
    }

    /// <summary>The live holder of <paramref name="definition"/> at <paramref name="text"/> or its default.</summary>
    /// <param name="definition">The limit.</param>
    /// <param name="text">A value text, or <see langword="null"/>.</param>
    /// <returns>The live holder.</returns>
    internal static Limit Live(LimitDefinition definition, string? text = null) => Writer(definition, text).Limit;

    /// <summary>Sets a writer by text through <see cref="LimitDefinition.TryParse"/>.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="text">The value text.</param>
    /// <exception cref="InvalidOperationException">The text is refused.</exception>
    internal static void Set(LimitWriter writer, string text)
    {
        if (!writer.Limit.Definition.TryParse(text, out LimitValue value, out string? problem) || !writer.TrySet(value,
            out problem))
        {
            throw new InvalidOperationException(problem);
        }
    }
}

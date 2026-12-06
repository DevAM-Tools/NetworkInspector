// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace TypedTexts;

/// <summary>The English texts of the fixture application.</summary>
public class SampleTexts : TextSet
{
#if !MISSING_MEMBER
    /// <summary>Title of the counter.</summary>
    public virtual string CounterTitle => "Counter";
#endif

    /// <summary>The counter value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    public virtual string CounterValue(long value) => "Counter " + value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>The German translation of the fixture texts.</summary>
public sealed class SampleTextsGerman : SampleTexts
{
#if !MISSING_MEMBER
    /// <inheritdoc/>
    public override string CounterTitle => "Zähler";
#endif

#if WRONG_OVERRIDE
    /// <summary>An override whose parameter type does not match the English member.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    public override string CounterValue(string value) => "Zähler " + value;
#endif
}

/// <summary>A consumer that reads a text member.</summary>
public static class Consumer
{
    /// <summary>The counter title in the given texts.</summary>
    /// <param name="texts">The texts.</param>
    /// <returns>The title.</returns>
    public static string Title(SampleTexts texts) => texts.CounterTitle;
}

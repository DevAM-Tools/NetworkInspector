// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Lists;

/// <summary>One computed row of the synthetic list: every value derives from its 0-based number, so 10^10 rows need no
/// storage.</summary>
/// <param name="Number">The 0-based number.</param>
/// <remarks>Immutable; thread-safe.</remarks>
public readonly record struct SampleRow(long Number)
{
    /// <summary>The row's time: the Unix epoch plus <see cref="Number"/> milliseconds, round-trip form.</summary>
    public string Time => DateTime.UnixEpoch.AddMilliseconds(Number).ToString("O", CultureInfo.InvariantCulture);

    /// <summary>The row's size: 40 to 1,499 (bytes of a made-up frame).</summary>
    public long Size => 40 + (Number % 1460);

    /// <summary>The row's text.</summary>
    public string Info => Invariant($"Item {Number + 1:N0}");

    /// <summary>The row's description: number (1-based) and size in a sentence. It repeats facts of other columns, so
    /// the copy text leaves
    /// it out.</summary>
    public string Description => Invariant($"Frame {Number + 1:N0} of {Size} bytes");

    /// <summary>The copy text: number (1-based), time, size, and text, joined by tabs; the description repeats them and
    /// is left out.</summary>
    public string CopyLine => Invariant($"{Number + 1}\t{Time}\t{Size}\t{Info}");
}

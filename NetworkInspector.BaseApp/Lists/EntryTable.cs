// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>The table form of an entry list: headings and fixed widths per column where all columns fit. Where the list
/// is at least as
/// wide as the sum of the columns' minimum widths, <see cref="EntryList{TItem}"/> shows one heading row above its
/// entries and lays every
/// entry on the same columns: the state mark first (stripe and state word), the main line, one column per fact, the
/// progress when the
/// table has one, and More last. Below that width each entry is a card.</summary>
/// <param name="StateTitle">The heading of the state column in the window language, for example <c>State</c>.</param>
/// <param name="MainTitle">The heading of the main column (title, second line, and note), for example
/// <c>Command</c>.</param>
/// <param name="FactWidthsRem">The width of each fact column in rem, in the order of the entries' facts; as many as the
/// list's
/// <see cref="EntryList{TItem}.FactNames"/>, which head the fact columns. Each finite and above 0.</param>
/// <param name="StateWidthRem">The width of the state column in rem; finite and above 0. A longer state word ends in an
/// ellipsis and
/// shows whole in its tooltip.</param>
/// <param name="MainMinRem">The least width of the main column in rem; finite and above 0. The main column takes all
/// the width the
/// other columns leave, at least this.</param>
/// <param name="ProgressTitle">The heading of the progress column, or null for a table without one (an entry's progress
/// then stands
/// below its main line, in the main column).</param>
/// <param name="ProgressWidthRem">The width of the progress column in rem when <paramref name="ProgressTitle"/> is set;
/// finite and
/// above 0.</param>
/// <remarks>
/// <para>Why fixed widths: a column sized by its content would size per entry, because each entry is its own grid; one
/// fixed track list
/// for the whole list makes every column start at the same x in every row. A value longer than its column ends in an
/// ellipsis, and its
/// tooltip holds it whole.</para>
/// <para>The record holds no check: <see cref="EntryList{TItem}"/> checks it when it takes it
/// (<see cref="EntryList{TItem}.Table"/>),
/// because the fact count must match the list's fact names, which the record does not know. Keep one instance per
/// language, as for the
/// fact names: the list builds its column style again only for another instance.</para>
/// </remarks>
/// <example><code>
/// &lt;EntryList TItem="CommandLogEntry" … FactNames="_FactNames"
///            Table="@(new EntryTable(_T.Column("state"), _T.Column("command"), [7, 6, 6]))" /&gt;
/// </code></example>
/// <seealso cref="EntryList{TItem}"/>
public sealed record EntryTable(string StateTitle, string MainTitle, IReadOnlyList<double> FactWidthsRem,
    double StateWidthRem = 6,
    double MainMinRem = 14, string? ProgressTitle = null, double ProgressWidthRem = 10);

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands;

/// <summary>One page of a list read: the entries, a cursor when more follow, and the sentence that says why the page
/// ended early.</summary>
/// <typeparam name="TEntry">The entry type of the list.</typeparam>
/// <param name="Entries">The entries of this page, in the list's order.</param>
/// <param name="Cursor">Opaque; pass it back to read the next page. <see langword="null"/> on the last page.</param>
/// <param name="Cut">
/// <see langword="null"/> when the page holds the rest of the list; otherwise the sentence naming what ended it, for
/// example
/// <c>Page cut at 5 rows: agent.pageRows is 5. Read on with the cursor.</c>
/// </param>
/// <remarks>Immutable; thread-safe. Related: <see cref="ReadPaging"/> (cuts the pages), <see cref="PageParameters"/>
/// (asks for one).</remarks>
public sealed record ReadPage<TEntry>(IReadOnlyList<TEntry> Entries, string? Cursor, string? Cut) where TEntry : class;

/// <summary>The parameters of a paged list read without a filter of its own.</summary>
/// <param name="PageSize">The most rows of this page, 1 to the ceiling of <c>agent.pageRows</c>; that ceiling when
/// omitted.</param>
/// <param name="Cursor">The cursor of the previous page of the same list; the first page when omitted.</param>
/// <remarks>Immutable; thread-safe. Related: <see cref="ReadPage{TEntry}"/>.</remarks>
public sealed record PageParameters(int? PageSize = null, string? Cursor = null);

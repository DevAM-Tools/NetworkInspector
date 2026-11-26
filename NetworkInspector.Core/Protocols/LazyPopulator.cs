// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Core.Protocols;

/// <summary>
/// Delegate for lazily populating the children of a container field.
/// Called at most once per container: when the field's children are first accessed, or immediately at registration when
/// a watch (or, for a skip-tree parse, the value cache) needs the children. Below a lazy ancestor, all lazy insertion methods create ordinary fields and
/// invoke the callback before returning. This includes fields below intermediate eager groups.
/// After the packet is sealed it may run on any thread that reads the packet; the packet guarantees that exactly one
/// thread executes each populator, so an implementation needs no synchronization of its own for its own output.
/// The populator can run after <c>Parse</c> returned, so it may capture only state that outlives the parse
/// (for example <see cref="ReadOnlyMemory{T}"/>), never the stack-only <see cref="ParseContext"/>.
/// <para>Implementations MUST NOT call protocol dispatch methods (TryCallNextProtocol*) and
/// MUST NOT mutate the packet index. The index is finalized eagerly in <c>Parse</c>.</para>
/// <para>Each callback must build its subtree exclusively from immutable inputs retained by the packet. Do not
/// capture mutable parser state. Other containers can run concurrently. A nested insertion uses the logical parent:
/// inserting a sibling beside a pre-seal outer field can create another independent outer field.</para>
/// <para>After the seal only the active owner can append under its container or under its own new descendants.
/// Changes to existing values, texts and the packet summary are refused. A materializing read inside a callback
/// does not wait for another in-progress callback; its result can be a partial tree. Consume complete views
/// from outside the callback. Complete all readers before recycling; stored fields and derived views belong to one parse.</para>
/// <para>The configured callback depth applies to inline calls as well. Reaching it records an error on the refused
/// container. Exceptions from ordinary callback code are recorded as packet errors and release the materialization claim.</para>
/// <para>Returns <see cref="ParseResult"/> to propagate errors back to the caller.
/// On success, the returned int value is not significant (convention: return 0).
/// On failure, the returned <see cref="ParseError"/> is attached as a child of the
/// lazy container field by the materialization infrastructure.</para>
/// </summary>
/// <param name="parentField">The lazy parent whose children should be populated.</param>
/// <returns>A <see cref="ParseResult"/> indicating success or describing the error.</returns>
public delegate ParseResult LazyPopulator(in MutField parentField);

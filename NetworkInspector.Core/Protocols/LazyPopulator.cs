// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Protocols;

#region Lazy populator context and delegate

/// <summary>A lazy field's cursor, input value and optional shared state. The input is available in Build and
/// Skip.</summary>
/// <remarks>
/// A callback can run after Parse returns and on a different thread. Use the input value, packet-owned immutable data,
/// immutable protocol settings or existing replay records. Shared state must outlive the callback. A materializing read
/// can reenter the writer. A callback writes only under its claimed container and descendants created during that
/// claim.
/// Complete all readers before recycling the packet. Perform protocol dispatch and index mutation in Parse.
/// Core records callback failures and depth-limit errors under the container and releases the claim.
/// </remarks>
public readonly ref struct LazyContext
{
    /// <summary>Reference to the callback input value stored on the caller's stack or container slot.</summary>
    private readonly ref readonly FieldValue _Input;

    /// <summary>Creates the callback context for this invocation.</summary>
    /// <param name="container">Mutable write cursor of the container being populated.</param>
    /// <param name="input">Input value supplied at lazy registration or reused from the container.</param>
    /// <param name="shared">Optional shared state object supplied at lazy registration.</param>
    internal LazyContext(in MutField container, ref readonly FieldValue input, object? shared)
    {
        Container = container;
        _Input = ref input;
        Shared = shared;
    }

    /// <summary>The cursor to append below. A Skip cursor has no stored field body.</summary>
    public MutField Container { get; }

    /// <summary>The input supplied at insertion, or the container's value when using the short overload.</summary>
    public ref readonly FieldValue Input => ref _Input;

    /// <summary>The shared object supplied at insertion, or <see langword="null"/>.</summary>
    public object? Shared { get; }
}

/// <summary>Builds the children of a deferred container. See <see cref="LazyContext"/> for callback rules.</summary>
/// <param name="context">The cursor, input value and shared object.</param>
/// <returns>Zero on success or an error to attach under the container.</returns>
public delegate ParseResult LazyPopulator(in LazyContext context);

#endregion

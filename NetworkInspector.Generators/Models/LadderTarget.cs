// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Generators.Models;

/// <summary>
/// The struct that <see cref="MutFieldLadderGenerator"/> fills with the typed custom-text overloads: what the generated
/// partial
/// declaration must repeat so that it merges with the hand-written one.
/// </summary>
/// <param name="Namespace">The namespace of the struct.</param>
/// <param name="TypeName">The simple name of the struct.</param>
/// <param name="Accessibility">The accessibility keyword of the struct (<c>public</c> or <c>internal</c>).</param>
/// <param name="IsReadOnly">Whether the struct is declared <c>readonly</c>.</param>
/// <param name="IsRefLike">Whether the struct is declared <c>ref</c>.</param>
/// <remarks>Thread safety: immutable. Equality is structural, so the incremental pipeline caches the extraction
/// step.</remarks>
internal sealed record LadderTarget(string Namespace, string TypeName, string Accessibility, bool IsReadOnly,
    bool IsRefLike);

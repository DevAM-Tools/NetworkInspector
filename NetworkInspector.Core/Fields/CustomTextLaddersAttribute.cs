// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Fields;

/// <summary>
/// Marks the partial struct that the <c>MutFieldLadderGenerator</c> of <c>NetworkInspector.Generators</c> fills with
/// the typed
/// custom-text overloads (<c>AppendWithCustomText</c>, <c>PrependWithCustomText</c>, <c>InsertAfterWithCustomText</c>,
/// and the
/// <c>Lazy</c> forms, each for 1 to 9 text parts). Compile-time marker only: nothing reads it at run time.
/// </summary>
/// <remarks>
/// Internal on purpose: the overloads are the public surface, the marker is a build detail. The marked struct must be
/// <see langword="partial"/> and must provide the plain members the overloads call (<c>Append</c>, <c>Prepend</c>,
/// <c>InsertAfter</c>, <c>AppendLazy</c>, <c>PrependLazy</c>, <c>InsertAfterLazy</c>, and the <c>...WithCustomText</c>
/// members that
/// take a <see cref="LazyString"/>). Sync: NetworkInspector.Generators/MutFieldLadderGenerator.cs (the metadata name).
/// </remarks>
[AttributeUsage(AttributeTargets.Struct, Inherited = false)]
internal sealed class CustomTextLaddersAttribute : Attribute;

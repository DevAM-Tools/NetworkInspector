// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>An interface or builder type named in metadata. Immutable value.</summary>
/// <param name="Namespace">The type's namespace.</param>
/// <param name="Name">The type's name (with the generic arity suffix, for example <c>IPluginModule`1</c>).</param>
/// <param name="Scope">The name of the referenced assembly that defines it; empty for a type of the plugin's own
/// module.</param>
internal readonly record struct InterfaceRef(string Namespace, string Name, string Scope);

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>The parameters of a command that takes none: on the wire an empty object <c>{}</c>.</summary>
public sealed record NoParameters;

/// <summary>The result of a command that answers nothing but success: on the wire <c>{}</c>.</summary>
public sealed record Done;

/// <summary>The result of a command that counts what it did or, in a dry run, what it would do.</summary>
/// <param name="Count">The number of items.</param>
public sealed record CountResult(int Count);

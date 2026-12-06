// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Popups;

/// <summary>The folder the import's file browser opens in; null opens the file browser's own start folder.</summary>
/// <param name="Folder">An absolute folder, or null.</param>
/// <remarks>Registered once by <see cref="SampleApplication.Configure"/>; an in-process test registers another instance
/// after it (the
/// last registration wins), so no environment variable or switch of the running sample decides it. Immutable.</remarks>
public sealed record SampleImportStart(string? Folder);

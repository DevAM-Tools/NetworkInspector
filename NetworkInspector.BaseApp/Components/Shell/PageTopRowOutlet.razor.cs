// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The outlet of the page top row inside the shell's top row: the default title, and the row a page renders
/// with
/// <see cref="PageTopRow"/>. Not meant for direct use: the shell renders it.</summary>
/// <seealso cref="PageTopRow"/>
public partial class PageTopRowOutlet
{
    /// <summary>The default title: the shown page's title, or the application's display name where no page
    /// shows.</summary>
    [Parameter, EditorRequired]
    public string Title { get; set; } = string.Empty;
}

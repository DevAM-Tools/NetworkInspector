// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages;

/// <summary>The card in place of a page that threw while rendering: the reason, the exception's message, and
/// <c>Try again</c>.
/// The rest of the shell is outside the page's boundary and keeps working. Not meant for direct use.</summary>
public partial class PageFaultCard
{
    /// <summary>The failure.</summary>
    [Parameter, EditorRequired]
    public Exception Failure { get; set; } = null!;

    /// <summary>The page title.</summary>
    [Parameter, EditorRequired]
    public string Title { get; set; } = string.Empty;

    /// <summary>Renders the page again.</summary>
    [Parameter]
    public EventCallback OnTryAgain { get; set; }

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>Checks the parameters.</summary>
    /// <exception cref="ArgumentNullException">No failure.</exception>
    protected override void OnParametersSet() => ArgumentNullException.ThrowIfNull(Failure);
}

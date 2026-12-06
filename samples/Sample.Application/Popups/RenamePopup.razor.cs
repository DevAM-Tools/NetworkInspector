// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Popups;

/// <summary>The view of the sample's rename popup: a name field and Cancel and Rename.</summary>
public partial class RenamePopup
{
    /// <summary>The sample's texts.</summary>
    [Inject]
    private ITexts<SampleTexts> _T { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Base { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The typed name (component state: it survives a language change).</summary>
    private string _Name = string.Empty;

    /// <summary>Whether the start name was taken.</summary>
    private bool _Started;

    /// <summary>The refusal of the last answer, or null.</summary>
    private string? _Refusal;

    /// <summary>Takes the start name once.</summary>
    protected override void OnParametersSet()
    {
        if (!_Started)
        {
            _Started = true;
            _Name = Parameters.Name;
        }
    }

    /// <summary>Answers with the typed name.</summary>
    /// <returns>A task.</returns>
    private async Task _RenameAsync() => _Refusal = await AnswerAsync("Rename", new RenameResult(_Name)).ConfigureAwait(true);
}

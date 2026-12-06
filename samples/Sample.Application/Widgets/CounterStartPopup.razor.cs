// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Widgets;

/// <summary>The creation popup of the counter widget: the start value, 0 to 1,000,000,000 (the popup type checks the
/// answer).</summary>
public partial class CounterStartPopup
{
    /// <summary>The sample texts.</summary>
    [Inject]
    private ITexts<SampleTexts> _T { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Base { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The typed value.</summary>
    private long _Value;

    /// <summary>Whether the parameters were taken once.</summary>
    private bool _Started;

    /// <summary>The refusal of the last answer, or null.</summary>
    private string? _Refusal;

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        if (!_Started)
        {
            _Started = true;
            _Value = Parameters.Value;
        }
    }

    /// <summary>Answers with the typed value.</summary>
    /// <returns>A task.</returns>
    private async Task _OkAsync() => _Refusal = await AnswerAsync("OK", new CounterWidgetState(_Value)).ConfigureAwait(
        true);
}

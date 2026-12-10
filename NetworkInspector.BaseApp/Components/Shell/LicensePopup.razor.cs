// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The license popup: a gate layer above everything in every window while the licenses are not accepted. It
/// starts with the
/// summary line (<c>312 entries · MIT 190 · Apache-2.0 80</c>), then the statement, the short hash, and the entries in
/// About's form
/// (<see cref="LicenseEntries"/> with its filter) in a full-window sheet (no outer margin on phones with a scrolling
/// header and pinned Accept; window less a narrow margin on larger viewports), and offers one action, Accept, where the
/// focus starts.
/// Escape and a press outside do nothing (the focus trap of kind <c>gate</c> has no close action), so acceptance is the
/// only way past
/// it. Not meant for direct use: the shell shows it whenever the licenses are not accepted.</summary>
/// <remarks>Accept runs <c>license.accept</c> with origin Ui, so every window and agent sees the same acceptance. A
/// broken inventory
/// disables Accept with the reason as its tooltip; the popup then stays. Thread safety: a component; every member runs
/// on the
/// window's circuit. Render mode: its parent's (Interactive Server in the shell).</remarks>
/// <seealso cref="LicenseEntries"/>
public partial class LicensePopup : IAsyncDisposable
{
    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's script calls.</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>Runs commands.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance.</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The dialog element.</summary>
    private ElementReference _Element;

    /// <summary>Whether the trap ran.</summary>
    private bool _Trapped;

    /// <summary>The refusal of the last accept, or null.</summary>
    private string? _Refusal;

    /// <summary>The summary line in the language of <see cref="_SummaryWith"/>.</summary>
    private string _Summary = string.Empty;

    /// <summary>The texts the summary line was built with; a language change builds it again.</summary>
    private BaseTexts? _SummaryWith;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>The gate.</summary>
    private LicenseGate _Gate => _Composition.Licenses;

    /// <summary>Whether the inventory is broken.</summary>
    private bool _Broken => _Gate.State == LicenseGateState.Broken;

    /// <summary>Builds the summary line once per window language from the same groups the list below shows, so its
    /// counts are the
    /// list's lines (plugin lines and <c>not stated</c> included).</summary>
    /// <remarks>Perf: the groups are built a second time here (the list builds its own), once per language over an
    /// immutable inventory
    /// of a few hundred entries; sharing them would hand the list's private state to the popup for no measurable
    /// gain.</remarks>
    protected override void OnParametersSet()
    {
        BaseTexts t = _T;
        if (ReferenceEquals(t, _SummaryWith))
        {
            return;
        }

        _SummaryWith = t;
        _Summary = LicenseEntries.SummaryOf(t, LicenseEntries.GroupsOf(t, _Composition));
    }

    /// <summary>Traps focus on the first interactive render; focus starts on Accept.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (RendererInfo.IsInteractive && !_Trapped)
        {
            _Trapped = true;
            await _Script.TrapFocusAsync(_Element, null, "gate").ConfigureAwait(true);
        }
    }

    /// <summary>Accepts the shown hash; a refusal shows its sentence right above Accept.</summary>
    /// <returns>A task.</returns>
    private async Task _AcceptAsync()
    {
        if (_Broken)
        {
            return;
        }

        string parameters = JsonSerializer.Serialize(new Dictionary<string, string> { ["hash"] = _Gate.Hash });
        JsonCommandAnswer answer = await _Commands.RunAsync("license.accept", parameters, toastOnRefusal: false).ConfigureAwait(true);
        _Refusal = answer.Ok
            ? null
            : answer.Error?.Message;
    }

    /// <summary>Releases the trap when the popup closes.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_Trapped)
        {
            await _Script.ReleaseDetachedAsync().ConfigureAwait(true);
        }

        GC.SuppressFinalize(this);
    }
}

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The reconnect and ended notice of the document, rendered statically by the document frame in the language
/// of the first
/// frame. Not meant for direct use.</summary>
/// <remarks>Static server render: it must exist before any circuit, because it is shown exactly when the circuit is
/// gone.</remarks>
public partial class ReconnectNotice
{
    /// <summary>The application's identity.</summary>
    [Inject]
    private ApplicationIdentity _Identity { get; set; } = null!;

    /// <summary>The composition (the texts).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The profile appearance (the language).</summary>
    [Inject]
    private Appearance _Appearance { get; set; } = null!;

    /// <summary>The base texts of the first frame.</summary>
    private BaseTexts _Texts = null!;

    /// <summary>Reads the texts.</summary>
    protected override void OnInitialized() => _Texts = _Composition.Texts.Get<BaseTexts>(_Appearance.Language);
}

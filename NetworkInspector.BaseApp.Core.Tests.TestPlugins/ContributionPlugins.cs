// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.TestPlugins;

/// <summary>Parameters of the popup <c>throwing.popup</c>.</summary>
/// <param name="Text">A text.</param>
public sealed record ThrowingPopupParameters(string Text = "");

/// <summary>The answer of the popup <c>throwing.popup</c>.</summary>
/// <param name="Text">A text.</param>
public sealed record ThrowingPopupResult(string Text = "");

/// <summary>
/// Contributions that fail: a page whose availability throws, a popup whose answer check throws, a close-impact
/// provider that
/// blocks on <see cref="HangingGate"/>, and a settings-applied handler that throws.
/// </summary>
[PluginEntry("Test.ThrowingContributions", "Throwing Contributions Plugin", "Contributions that throw or hang.")]
public sealed class ThrowingContributionsPlugin : ITestPlugin
{
    /// <summary>The popup whose answer check throws.</summary>
    public static PopupType<ThrowingPopupParameters, ThrowingPopupResult> Popup { get; } = new("throwing.popup", LocalText.Fixed("Throwing popup"),
        "Throwing Contributions Plugin", checkAnswer: static _ => throw new InvalidOperationException("check boom"));

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddPage(new PageDeclaration("throwing.page", LocalText.Fixed("Throwing page"), "bug", MenuPlace.Application, 0, false, null,
            "Throwing Contributions Plugin", Availability: static () => throw new InvalidOperationException("availability boom")));
        builder.AddPopupType(Popup);
        builder.AddCloseImpact(static () =>
        {
            _ = HangingGate.Wait();
            return [];
        });
    }

    /// <inheritdoc/>
    public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.SettingsApplied += static (_, _) => throw new InvalidOperationException("settings boom");
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// Contributions that hang on <see cref="HangingGate"/>: a page whose availability blocks and a popup whose answer
/// check blocks.
/// The application must abandon both at <c>plugins.callTimeout</c> and keep queue <c>app</c> going.
/// </summary>
[PluginEntry("Test.HangingUi", "Hanging UI Plugin", "UI contributions that hang.")]
public sealed class HangingUiPlugin : ITestPlugin
{
    /// <summary>The popup whose answer check blocks until the gate opens.</summary>
    public static PopupType<ThrowingPopupParameters, ThrowingPopupResult> Popup { get; } = new("hanging.popup", LocalText.Fixed("Hanging popup"),
        "Hanging UI Plugin", checkAnswer: static values =>
        {
            _ = HangingGate.Wait();
            return null;
        });

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddPage(new PageDeclaration("hanging.page", LocalText.Fixed("Hanging page"), "bug", MenuPlace.Application, 0, false, null,
            "Hanging UI Plugin", Availability: static () =>
            {
                _ = HangingGate.Wait();
                return new PageAvailability(true, null);
            }));
        builder.AddPopupType(Popup);
    }

    /// <inheritdoc/>
    public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken) => ValueTask.CompletedTask;
}

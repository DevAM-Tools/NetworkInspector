// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The error boundary of one welcome or about item: a throwing item is left out in every window, with one
/// Error message per item and run that names it. Not meant for direct use: the shell renders it.</summary>
/// <remarks>The failed set lives in the shell contributions, so a second window skips the item without rendering it and
/// the Error is
/// not repeated on each render.</remarks>
public sealed class ContributionBoundary : ErrorBoundaryBase
{
    /// <summary>The item id (unique per bar).</summary>
    [Parameter, EditorRequired]
    public string ItemId { get; set; } = string.Empty;

    /// <summary>The item's component.</summary>
    [Parameter, EditorRequired]
    public Type Component { get; set; } = null!;

    /// <summary>The owner name the Error names as its source.</summary>
    [Parameter, EditorRequired]
    public string OwnerName { get; set; } = string.Empty;

    /// <summary>The words that start the message: <c>Welcome content</c>, <c>About content</c>.</summary>
    [Parameter, EditorRequired]
    public string Kind { get; set; } = string.Empty;

    /// <summary>The web registrations (the failed set).</summary>
    [Inject]
    private WebRegistrations _Web { get; set; } = null!;

    /// <summary>The composition (the messages).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The message text of an exception, or a fixed text when its getter throws (a hostile exception
    /// type).</summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The text.</returns>
    internal static string SafeMessage(Exception exception)
    {
        try
        {
            return exception.Message;
        }
        catch (Exception)
        {
            return "(message unavailable)";
        }
    }

    /// <summary>Checks the parameters.</summary>
    /// <exception cref="ArgumentException">The id or the kind is empty, or no component.</exception>
    protected override void OnParametersSet()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ItemId);
        ArgumentException.ThrowIfNullOrWhiteSpace(Kind);
        ArgumentNullException.ThrowIfNull(Component);
    }

    /// <summary>Renders the item unless it failed in this run.</summary>
    /// <param name="builder">The builder.</param>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (CurrentException is not null || _Web.Shell.IsFailed(ItemId))
        {
            return;
        }

        builder.OpenComponent(0, Component);
        builder.CloseComponent();
    }

    /// <summary>Marks the item failed and emits its one Error.</summary>
    /// <param name="exception">The failure.</param>
    /// <returns>A completed task.</returns>
    protected override Task OnErrorAsync(Exception exception)
    {
        if (_Web.Shell.TryMarkFailed(ItemId))
        {
            _Composition.Messages.Emit(MessageType.Error, OwnerName, Invariant(
                $"{Kind} {ItemId} failed: {SafeMessage(exception)}"), exception);
        }

        return Task.CompletedTask;
    }
}

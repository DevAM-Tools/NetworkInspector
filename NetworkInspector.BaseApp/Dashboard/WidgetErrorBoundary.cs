// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Dashboard;

/// <summary>The error boundary of a widget's view: renders its content, or after a failure the failure panel with
/// Retry.</summary>
/// <remarks>Each failure calls <see cref="OnFailure"/> once (the frame emits one Error). Not meant for direct use:
/// <see cref="WidgetFrame"/> renders it
/// (public because Razor finds only public components).</remarks>
public sealed class WidgetErrorBoundary : ErrorBoundaryBase
{
    /// <summary>Hears every failure once.</summary>
    [Parameter]
    public Func<Exception, Task>? OnFailure { get; set; }

    /// <summary>The widget title for the failure panel.</summary>
    [Parameter]
    public string Title { get; set; } = string.Empty;

    /// <summary>The Retry of the failure panel; without it Retry recovers this boundary only.</summary>
    [Parameter]
    public EventCallback OnRetry { get; set; }

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <inheritdoc/>
    protected override Task OnErrorAsync(Exception exception) => OnFailure is { } failure
        ? failure(exception)
        : Task.CompletedTask;

    /// <inheritdoc/>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (CurrentException is null)
        {
            builder.AddContent(0, ChildContent);
            return;
        }

        BaseTexts t = _Texts.Current;
        builder.OpenElement(1, "div");
        builder.AddAttribute(2, "class", "ni-widget-failed");
        builder.AddAttribute(3, "role", "alert");
        builder.OpenElement(4, "p");
        builder.AddContent(5, t.WidgetFailed(Title));
        builder.CloseElement();
        builder.OpenElement(6, "button");
        builder.AddAttribute(7, "type", "button");
        builder.AddAttribute(8, "class", "ni-button");
        builder.AddAttribute(9, "data-test", "widget-retry");
        builder.AddAttribute(10, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, _RetryAsync));
        builder.AddContent(11, t.WidgetRetry);
        builder.CloseElement();
        builder.CloseElement();
    }

    /// <summary>Retry: the frame's (which recovers both boundaries) or this one's.</summary>
    /// <returns>A task.</returns>
    private Task _RetryAsync()
    {
        if (OnRetry.HasDelegate)
        {
            return OnRetry.InvokeAsync();
        }

        Recover();
        return Task.CompletedTask;
    }
}

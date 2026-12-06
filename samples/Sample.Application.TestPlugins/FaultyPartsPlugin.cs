// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins;

/// <summary>The empty state of the faulty widgets.</summary>
public sealed record FaultyWidgetState;

/// <summary>A test plugin whose parts fail on purpose: a page that throws, a status item that throws, a command that
/// never returns,
/// a widget that throws on its first render, a widget one of whose header tools throws in its state check, and a
/// blocked widget.
/// The shell, the dashboard, and the command queues of others must keep working.</summary>
[PluginEntry("testplugins.faulty", "Faulty Parts Plugin", "Parts that fail on purpose.")]
public sealed class FaultyPartsPlugin : ISamplePlugin
{
    /// <summary><c>faulty.hang</c>: never answers until cancelled (a read, so it holds no queue).</summary>
    public static CommandDefinition<NoParameters, Done> Hang { get; } = new("faulty.hang", "Never answers until cancelled.", CommandKind.Read);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        string owner = builder.Plugin.UiName;
        builder.AddPage<FaultyPage>(new PageDeclaration("faulty.page", LocalText.Fixed("Faulty page"), Icons.Warning, MenuPlace.Application,
            410,
            ReachableBeforeAcceptance: false, ParametersType: null, builder.Plugin.Name));
        _ = builder.AddStatusItem("faulty.status", 60, static () => throw new InvalidOperationException("The faulty status item failed on purpose."));
        builder.AddCommand(Hang, static async (_, context) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, context.Cancellation).ConfigureAwait(false);
            return CommandResult.Ok<Done>(new());
        });
        builder.AddWidget<FailingWidget, FaultyWidgetState>(new WidgetType<FaultyWidgetState>("faulty.failing", LocalText.Fixed("Failing widget"),
            16, new(), owner));
        builder.AddWidget<FailingHeaderWidget, FaultyWidgetState>(new WidgetType<FaultyWidgetState>("faulty.failingheader",
            LocalText.Fixed("Failing header widget"), 16, new(), owner));
        builder.AddWidget<BlockedWidget, FaultyWidgetState>(new WidgetType<FaultyWidgetState>("faulty.blocked", LocalText.Fixed("Blocked widget"),
            16,
            new(), owner));
    }
}

/// <summary>The page that throws whenever it renders interactively (the prerender shows nothing of it).</summary>
public partial class FaultyPage
{
    /// <summary>Throws on every interactive render.</summary>
    /// <exception cref="InvalidOperationException">Always, when interactive.</exception>
    protected override void OnInitialized()
    {
        if (RendererInfo.IsInteractive)
        {
            throw new InvalidOperationException("The faulty page failed on purpose.");
        }
    }
}

/// <summary>The widget that throws on its first render in the process; Retry renders it.</summary>
public partial class FailingWidget
{
    /// <summary>1 after the first render threw.</summary>
    private static int _Thrown;

    /// <summary>Throws the first time.</summary>
    /// <exception cref="InvalidOperationException">The first time.</exception>
    protected override void OnParametersSet()
    {
        if (Interlocked.Exchange(ref _Thrown, 1) == 0)
        {
            throw new InvalidOperationException("The failing widget failed on purpose.");
        }
    }
}

/// <summary>The widget with a healthy body and two header tools: one writes a status line, the state check of the other
/// throws on
/// every render, so the frame leaves that tool out with one Error.
/// Sync: WidgetFrameJourneyTests (the ids, the tooltip, the status).
/// </summary>
public partial class FailingHeaderWidget
{
    /// <inheritdoc/>
    protected override IReadOnlyList<Tool> Tools =>
    [
        new("faulty-tool-ok", "Status line", Icons.Info, "Write a status line", _WriteStatusAsync),
        new("faulty-tool-throwing", "Throwing", Icons.Warning, "Throws in its state check", static () => Task.CompletedTask,
            state: static () => throw new InvalidOperationException("The tool check failed on purpose.")),
    ];

    /// <summary>Writes the status line <c>The tool ran.</c></summary>
    /// <returns>A completed task.</returns>
    private Task _WriteStatusAsync()
    {
        SetStatus(new WidgetStatus(StatusState.None, [new WidgetStatusPart("The tool ran.")]));
        return Task.CompletedTask;
    }
}

/// <summary>The widget that blocks itself with a reason; its frame offers Close.</summary>
public partial class BlockedWidget
{
    /// <summary>Sets the block reason.</summary>
    protected override void OnInitialized() => SetBlock("Waiting for a source that never comes.");
}

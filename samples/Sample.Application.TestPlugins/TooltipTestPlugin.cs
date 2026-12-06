// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins;

/// <summary>A test plugin for hostile tooltips: <c>testtips.hostile</c> emits a message and starts a job whose texts
/// hold markup
/// and a long word, and the page <c>testtips.page</c> has a tool whose tooltip holds the same, a tooltip function that
/// throws, and
/// one that works. The tooltip layer must show every text as text, run no script, and keep working past the throwing
/// owner.</summary>
/// <remarks>
/// Sync: TooltipTests (the command, the page id, data-test=tip-hostile-tool, tip-throwing, tip-working, the owner name
/// in the Error, the texts).</remarks>
[PluginEntry("testplugins.tooltips", "Tooltip Test Plugin", "Hostile tooltip texts and a tooltip function that throws.")]
public sealed class TooltipTestPlugin : ISamplePlugin
{
    /// <summary>Markup that would add an image and run a script if a tooltip took it as HTML.</summary>
    internal const string Markup = "<img src=x onerror=alert(1)><b>x</b>";

    /// <summary><c>testtips.hostile</c>: emits one Info message with <see cref="HostileText"/> and starts a job whose
    /// name holds
    /// <see cref="Markup"/> and whose status is <see cref="HostileText"/>.</summary>
    public static CommandDefinition<NoParameters, Done> Hostile { get; } = new("testtips.hostile",
        "Emits a message and starts a job whose texts hold markup and a long word.", CommandKind.Change);

    /// <summary>The markup, a line break, and a line of 2,000 characters without a space.</summary>
    internal static string HostileText { get; } = Markup + "\n" + new string('w', 2000);

    /// <summary>The job's name: the markup and a long word, within the 200 characters a job name may have.</summary>
    internal static string HostileJobName { get; } = Markup + " " + new string('w', 150);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        IMessageSink messages = builder.Messages;
        JobManager jobs = builder.Jobs;
        string owner = builder.Plugin.UiName;
        builder.AddPage<TooltipTestPage>(new PageDeclaration("testtips.page", LocalText.Fixed("Tooltip test"), Icons.Info, MenuPlace.Application,
            420,
            ReachableBeforeAcceptance: false, ParametersType: null, builder.Plugin.Name));
        builder.AddCommand(Hostile, (_, _) =>
        {
            messages.Emit(MessageType.Info, "test", HostileText);

            // The job reports the text as its status and ends at once; it stays in the list as ended.
            bool started = jobs.TryStart(new JobRequest(HostileJobName, "Holds a hostile name.", "test.tips", owner), job =>
            {
                job.Progress.SetStatus(HostileText);
                return ValueTask.CompletedTask;
            }, out _, out _);
            return ValueTask.FromResult(started
                ? CommandResult.Ok<Done>(new())
                : CommandResult.Fail<Done>(new CommandError(CommandErrorCode.Failed, "The job did not start.")));
        });
    }
}

/// <summary>The page of <see cref="TooltipTestPlugin"/>: a tool with a hostile tooltip, a target whose tooltip function
/// throws,
/// one whose function answers <c>Working tooltip</c>, one that answers <c>Stale tooltip</c>, a target without a
/// tooltip, and a
/// list of three rows whose row tooltip throws.</summary>
/// <remarks>Render mode: the shell's (Interactive Server). Not thread-safe: the renderer calls it on its
/// dispatcher.</remarks>
public partial class TooltipTestPage : IDisposable
{
    /// <summary>The owner named in the Errors of the throwing function.</summary>
    private const string _Owner = "Tooltip Test Plugin";

    /// <summary>The window's tooltip texts computed when shown.</summary>
    [Inject]
    private TipSources _Tips { get; set; } = null!;

    /// <summary>The composition (the list's rows report through its messages).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The source that throws.</summary>
    private TipSource? _Throwing;

    /// <summary>The source that works.</summary>
    private TipSource? _Working;

    /// <summary>The source whose answer a test drops by moving focus before it arrives.</summary>
    private TipSource? _Stale;

    /// <summary>The rows of the list.</summary>
    private ThreeRows _Rows = null!;

    /// <summary>The hostile tooltip of the tool.</summary>
    private static string _HostileText => TooltipTestPlugin.HostileText;

    /// <summary>Registers the sources under the plugin's UI name and creates the rows.</summary>
    protected override void OnInitialized()
    {
        _Throwing = _Tips.Register(static () => throw new InvalidOperationException("The tooltip failed on purpose."), _Owner);
        _Working = _Tips.Register(static () => "Working tooltip", _Owner);
        _Stale = _Tips.Register(static () => "Stale tooltip", _Owner);
        _Rows = new ThreeRows(_Composition.Messages);
    }

    /// <summary>The row tooltip of the list: always throws.</summary>
    /// <param name="row">The row.</param>
    /// <returns>Never.</returns>
    /// <exception cref="InvalidOperationException">Always.</exception>
    private static string _ThrowingRowTip(string row) => throw new InvalidOperationException("The row tooltip of " + row + " failed on purpose.");

    /// <summary>Ends the registrations.</summary>
    public void Dispose()
    {
        _Throwing?.Dispose();
        _Working?.Dispose();
        _Stale?.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Three fixed rows (<c>Row 1</c> to <c>Row 3</c>). Thread-safe: immutable.</summary>
    /// <param name="messages">Where a throwing change handler is reported.</param>
    private sealed class ThreeRows(IMessageSink messages) : NetworkInspector.BaseApp.Core.Rows.RowSource<string>(
        messages)
    {
        /// <summary>The rows.</summary>
        private static readonly string[] Texts = ["Row 1", "Row 2", "Row 3"];

        /// <inheritdoc/>
        public override long Count => Texts.Length;

        /// <inheritdoc/>
        public override long Generation => 1;

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(long first, Memory<string> buffer, CancellationToken cancellationToken)
        {
            // A read outside the rows copies nothing.
            if (first < 0 || first >= Texts.Length)
            {
                return ValueTask.FromResult(0);
            }

            int count = (int)Math.Min(buffer.Length, Texts.Length - first);
            Texts.AsSpan((int)first, count).CopyTo(buffer.Span);
            return ValueTask.FromResult(count);
        }
    }
}

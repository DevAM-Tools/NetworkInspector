// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>Parameters of <c>app.exit</c>: none.</summary>
public sealed record AppExitParameters();

/// <summary>One kind of thing that closing the application affects, with its count in words and what happens to
/// it.</summary>
/// <param name="Kind"><c>jobs</c> (the running jobs), <c>agents</c> (the connected agent clients), <c>windows</c> (the
/// open windows
/// besides the one that asks; every window for an agent's own call), or <c>closeLine</c> (one group of the close lines
/// of the
/// application and its plugins).</param>
/// <param name="Count">How many things of the kind are affected; 1 or more (a kind with nothing affected has no
/// section).</param>
/// <param name="Title">The count in words, for example <c>1 running job</c>; the group name for a <c>closeLine</c>
/// section, for example
/// <c>Sample Application</c>. Untrusted: a plugin chooses its group name.</param>
/// <param name="Consequence">What closing does to them, for example <c>Cancelled when the application closes.</c>; the
/// line's text for a
/// <c>closeLine</c> section (several lines of one group joined with <c> · </c>). Untrusted: a plugin chooses its line
/// text.</param>
/// <param name="Items">One entry per affected thing where the kind names them: a job as
/// <c>{kind} · {name} {instance}</c>, for example
/// <c>sample.job.count · Count to 0 1 Front door</c>; an agent by the name its client states. Empty for <c>windows</c>
/// and
/// <c>closeLine</c>. Untrusted: job names come from plugins, agent names from the clients.</param>
/// <seealso cref="CloseReport"/>
public sealed record CloseSection(string Kind, int Count, [property: UntrustedText] string Title,
    [property: UntrustedText] string Consequence,
    [property: UntrustedText] IReadOnlyList<string> Items);

/// <summary>The unapplied edits of one Settings tab: values set but not applied, lost when the application
/// closes.</summary>
/// <param name="Tab">The tab as the Settings page and <c>ui.navigate</c> take it: <c>application</c>, <c>profile</c>,
/// or an instance
/// such as <c>counter:1</c>.</param>
/// <param name="TabName">The name the tab shows: <c>Application</c>, <c>Profile</c>, or the instance badge text such as
/// <c>1 Front door</c>. Untrusted: people and agents choose instance names.</param>
/// <param name="Count">How many values of the tab wait for Apply; 1 or more.</param>
/// <param name="FirstKey">The key of the first edited setting in the tab's order, for example
/// <c>sample.counter.step</c>; the review of
/// the tab searches for it.</param>
/// <seealso cref="CloseReport"/>
public sealed record CloseLost(string Tab, [property: UntrustedText] string TabName, int Count, string FirstKey);

/// <summary>What ending the application affects, what would be lost, and what is kept.</summary>
/// <param name="Affected">One line per group, the windows first, then the lines of the base, the application, and its
/// plugins; for
/// example ("Windows", "1 window") and ("Jobs", "1 running job will be stopped.").</param>
/// <param name="Exiting">True when the application is ending; false for a dry run.</param>
/// <param name="Sections">One section per affected kind in the order jobs, agents, windows, then the close-line groups;
/// empty when
/// nothing else is affected.</param>
/// <param name="Lost">One entry per Settings tab with unapplied edits, in the tab order of the Settings page; empty
/// when none.</param>
/// <param name="Saved">What is saved and restored at the next start, in the language of the answer.</param>
/// <remarks><see cref="Affected"/> stays for callers that read the lines; <see cref="Sections"/> holds the same facts
/// with counts and
/// consequences. A throwing close line of a plugin is left out of both, with one Error in Messages.
/// Sync: docs/agents.md § Ending the
/// application (the members and the order of the sections).</remarks>
/// <seealso cref="CloseReport"/>
public sealed record AppExitResult(IReadOnlyList<CloseImpactLine> Affected, bool Exiting,
    IReadOnlyList<CloseSection>? Sections = null,
    IReadOnlyList<CloseLost>? Lost = null, IReadOnlyList<string>? Saved = null);

/// <summary>The command <c>app.exit</c>: lists what ending affects and, unless a dry run, ends the run. Stateless;
/// thread-safe.</summary>
/// <remarks>No popup: non-UI origins need <c>confirm</c> (pipeline rule); the UI asks through its own popup.</remarks>
internal static class AppExitCommand
{
    /// <summary>The language of the answer's texts: agents read English, like the other command answers.</summary>
    private const string _AnswerLanguage = "en";

    /// <summary><c>app.exit</c>.</summary>
    internal static CommandDefinition<AppExitParameters, AppExitResult> Exit { get; } = new("app.exit",
        "Ends the application: closes its windows, stops jobs and plugins, and exits with code 0.", CommandKind.Destructive, supportsDryRun: true,
        examples: [new CommandExample("End the application", "{}")]);

    /// <summary>Registers the command.</summary>
    /// <param name="commands">The registry.</param>
    /// <param name="web">The registrations the handler reads.</param>
    public static void Register(CommandRegistry commands, WebRegistrations web)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(web);
        commands.Add(Exit, (_, context) => ExitAsync(web, context), WebMessages.Owner);
    }

    /// <summary>Lists the affected parts and ends the run unless a dry run.</summary>
    /// <param name="web">The registrations.</param>
    /// <param name="context">The call.</param>
    /// <returns>The answer; before the composition exists only the windows line and empty sections, lost edits, and
    /// saved list.</returns>
    internal static async ValueTask<CommandResult<AppExitResult>> ExitAsync(WebRegistrations web,
        CommandContext context)
    {
        // 1. What closing affects, from one read of every part. The call is no window's own (an agent, the CLI, or
        // the UI's exit
        // entry), so the windows section counts every window. The windows line comes first (also 0), then the close
        // lines.
        AppExitResult result;
        if (web.Composition is { } composition)
        {
            CloseReport report = await CloseReport.BuildAsync(composition, web, composition.Texts.Get<BaseTexts>(
                _AnswerLanguage), askingWindow: false)
                .ConfigureAwait(false);
            List<CloseImpactLine> lines = [_WindowsLine(report.Windows), .. report.Lines];
            result = new AppExitResult(lines, false, report.Sections, report.Lost, report.Saved);
        }
        else
        {
            result = new AppExitResult([_WindowsLine(web.Windows.Count)], false, [], [], []);
        }

        if (context.DryRun)
        {
            return CommandResult.Ok(result);
        }

        // 2. The host's graceful stop lets the answer of this request complete before it closes the connection.
        web.Stop?.Request();
        return CommandResult.Ok(result with { Exiting = true });
    }

    /// <summary>The windows line of <see cref="AppExitResult.Affected"/>.</summary>
    /// <param name="windows">The open windows.</param>
    /// <returns>For example ("Windows", "1 window") or ("Windows", "0 windows").</returns>
    private static CloseImpactLine _WindowsLine(int windows) => new("Windows", windows == 1
        ? "1 window"
        : Invariant($"{windows} windows"));
}

/// <summary>Counts the open windows (one Blazor circuit per window) and tells <see cref="WindowCounter"/> whose
/// connection is up, so
/// the stop can wait for the connected windows to end.</summary>
/// <param name="web">The registrations holding the counter.</param>
/// <remarks>One instance per circuit (scoped); the counter is thread-safe.</remarks>
internal sealed class WindowCircuitHandler(WebRegistrations web) : CircuitHandler
{
    /// <inheritdoc/>
    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        web.Windows.Opened();
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        web.Windows.ConnectionUp(circuit.Id);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        web.Windows.ConnectionDown(circuit.Id);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        web.Windows.Closed(circuit.Id);
        return Task.CompletedTask;
    }
}

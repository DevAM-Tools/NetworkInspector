// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>Runs commands for the controls of one window: every UI action is a command with origin Ui, through the one
/// pipeline
/// agents use too.</summary>
/// <param name="composition">The composition (its pipeline).</param>
/// <param name="toasts">The window's toasts: a refused command shows its sentence there unless the caller shows it
/// itself.</param>
/// <remarks>Scoped (one per window); call on the circuit's dispatcher. Thread safety: the pipeline is
/// thread-safe.</remarks>
internal sealed class ShellCommands(CoreComposition composition, ToastService toasts)
{
    /// <summary>Runs one command.</summary>
    /// <param name="name">The command name.</param>
    /// <param name="parametersJson">The parameters as JSON, or null for <c>{}</c>.</param>
    /// <param name="target">The target instance, or null.</param>
    /// <param name="confirm">Whether the person confirmed (destructive commands).</param>
    /// <param name="toastOnRefusal">Whether a refusal shows its sentence as an Error toast.</param>
    /// <param name="dryRun">Whether the command only answers what it would do (a preview before the person
    /// confirms).</param>
    /// <param name="cancellationToken">Cancels the command while it is running.</param>
    /// <returns>The answer.</returns>
    internal async Task<JsonCommandAnswer> RunAsync(string name, string? parametersJson = null, string? target = null,
        bool confirm = false,
        bool toastOnRefusal = true, bool dryRun = false, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        byte[] utf8 = Encoding.UTF8.GetBytes(parametersJson ?? "{}");
        JsonCommandAnswer answer = await composition.Commands.RunJsonAsync(name, utf8, CommandOrigin.Ui,
            new CommandCallOptions(target, dryRun, confirm),
            cancellationToken).ConfigureAwait(true);
        if (!answer.Ok && toastOnRefusal && answer.Error is { } error && error.Code != CommandErrorCode.Cancelled)
        {
            toasts.Show(error.Message, ToastKind.Error);
        }

        return answer;
    }
}

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Tool;

/// <summary>
/// A tool without UI that composes the same core as an application: it reads the licenses, accepts them with the hash
/// it read,
/// lists the messages, and prints the short hash and the command log.
/// </summary>
internal static class Program
{
    /// <summary>Runs the tool.</summary>
    /// <param name="args"><c>--settings-path &lt;folder&gt;</c>.</param>
    /// <returns>0 when <c>messages.list</c> answered ok; otherwise the start's exit code or 1.</returns>
    internal static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        string? settingsPath = null;
        for (int index = 0; index < args.Length - 1; index++)
        {
            if (string.Equals(args[index], "--settings-path", StringComparison.Ordinal))
            {
                settingsPath = args[index + 1];
            }
        }

        // Compose: the identity of the tool, no UI.
        ApplicationIdentity identity = new("Test.Tool", "Test Tool", "TestTool", "1.0.0");
        CoreBuilder builder = new(new CoreOptions(identity, StartMode.Tool, settingsPath, null, [], null));
        CoreStartResult start = await builder.BuildAsync(CancellationToken.None).ConfigureAwait(false);
        if (start.Composition is null)
        {
            await Console.Error.WriteLineAsync(start.Problem).ConfigureAwait(false);
            return start.ExitCode;
        }

        await using CoreComposition core = start.Composition;
        return await _RunAsync(core).ConfigureAwait(false);
    }

    /// <summary>Reads, accepts, lists, and prints.</summary>
    /// <param name="core">The composed core.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> _RunAsync(CoreComposition core)
    {
        CommandCallOptions options = new();
        PageParameters none = new();
        CommandResult<LicenseReadResult> read = await core.Commands.RunAsync(LicenseCommands.Read, none, CommandOrigin
            .Cli, options, CancellationToken.None)
            .ConfigureAwait(false);
        if (!read.IsOk)
        {
            await Console.Error.WriteLineAsync(read.Error.Message).ConfigureAwait(false);
            return 1;
        }

        LicenseAcceptParameters accept = new(read.Value!.Hash);
        CommandResult<LicenseAcceptResult> accepted = await core.Commands.RunAsync(LicenseCommands.Accept, accept,
            CommandOrigin.Cli, options,
            CancellationToken.None).ConfigureAwait(false);
        JsonCommandAnswer messages = await core.Commands.RunJsonAsync("messages.list", "{}"u8.ToArray(), CommandOrigin.Cli, options,
            CancellationToken.None)
            .ConfigureAwait(false);

        // Report: one line per step, then the command log oldest first.
        string acceptText = accepted.IsOk
            ? "ok"
            : accepted.Error.Message;
        string messagesText = messages.Ok
            ? "ok"
            : messages.Error?.Message ?? "failed";
        Console.WriteLine(Invariant($"hash {LicenseHash.Short(read.Value.Hash)}"));
        Console.WriteLine(Invariant($"accept {acceptText}"));
        Console.WriteLine(Invariant($"messages.list {messagesText}"));
        foreach (CommandLogEntry entry in core.Commands.Log.Read().Reverse())
        {
            Console.WriteLine(Invariant($"log {entry.Sequence} {entry.Name} {entry.Outcome}"));
        }

        return messages.Ok
            ? 0
            : 1;
    }
}

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>Sends the console stop signal to a child process that has its own console and process group (the children
/// of the tests
/// are started so): Ctrl+Break on Windows, SIGINT elsewhere.</summary>
/// <remarks>Windows: this process leaves its console, attaches to the child's hidden one, raises Ctrl+Break for the
/// child's process
/// group, and leaves again; its own output goes through pipes, and every child of the tests is started with
/// <c>CreateNoWindow</c>,
/// so no console window appears afterwards (the run guard would report one). Ctrl+Break, not Ctrl+C: Windows turns
/// Ctrl+C off in a
/// new process group and raises Ctrl+C only for a whole console, while Ctrl+Break can target one group; the application
/// handles
/// both as the same stop signal. Elsewhere: <c>kill -INT</c> as a child without a window. Classes that use it run alone
/// (<c>[NotInParallel("console")]</c>): two attaches at once would race. Not thread-safe.</remarks>
internal static partial class StopSignal
{
    /// <summary>The console control event Ctrl+Break.</summary>
    private const uint _CtrlBreak = 1;

    /// <summary>Raises the stop signal for the child.</summary>
    /// <param name="process">The child, started with its own process group.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The child's console could not be reached or the signal not
    /// raised.</exception>
    public static async Task SendAsync(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        if (OperatingSystem.IsWindows())
        {
            _SendCtrlBreak(process);
            return;
        }

        ProcessStartInfo start = new("kill") { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("-INT");
        start.ArgumentList.Add(process.Id.ToString(CultureInfo.InvariantCulture));
        using Process kill = Process.Start(start) ?? throw new InvalidOperationException("kill did not start.");
        await kill.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        if (kill.ExitCode != 0)
        {
            throw new InvalidOperationException(Invariant($"kill -INT {process.Id} ended with {kill.ExitCode}."));
        }
    }

    /// <summary>Raises Ctrl+Break for the child's process group in its console (Windows).</summary>
    /// <param name="process">The child.</param>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void _SendCtrlBreak(Process process)
    {
        _ = _FreeConsole();
        if (_AttachConsole((uint)process.Id) == 0)
        {
            throw new InvalidOperationException(Invariant($"The console of process {process.Id} could not be reached."));
        }

        try
        {
            if (_GenerateConsoleCtrlEvent(_CtrlBreak, (uint)process.Id) == 0)
            {
                throw new InvalidOperationException(Invariant($"The stop signal could not be raised for process {process.Id}."));
            }
        }
        finally
        {
            _ = _FreeConsole();
        }
    }

    [LibraryImport("kernel32.dll", EntryPoint = "FreeConsole")]
    private static partial int _FreeConsole();

    [LibraryImport("kernel32.dll", EntryPoint = "AttachConsole")]
    private static partial int _AttachConsole(uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "GenerateConsoleCtrlEvent")]
    private static partial int _GenerateConsoleCtrlEvent(uint ctrlEvent, uint processGroupId);
}

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Testing.TestRun;

/// <summary>Keeps the Windows application-error and critical-error dialogs out of every test run: a process of the run
/// that ends on an unhandled exception ends without a window. Every child the tests start (the sample, tools) inherits
/// the setting.</summary>
/// <remarks>
/// <para>Why: some tests end a process on purpose (a plugin thread that throws in the sample), and a test host itself
/// ends on an unhandled exception when the test platform rejects its command line (an invalid tree-node filter).
/// Windows
/// then shows a modal "application error" dialog unless the process that started the run switched it off: a run started
/// from a Node.js-based tool inherits the switch, a run started from an agent sandbox or a plain console does not. The
/// dialog waits for the person, and the run guard cannot see it, because a system process draws it, not a process of
/// the run.</para>
/// <para>Mechanism: the process error mode gets <c>SEM_FAILCRITICALERRORS</c>, <c>SEM_NOGPFAULTERRORBOX</c>, and
/// <c>SEM_NOOPENFILEERRORBOX</c> from a module initializer, which runs before the test platform's own code, so a crash
/// while the platform reads its command line is covered too. Windows hands a process's error mode to every process it
/// starts unless the start asks for the default mode;
/// <see cref="System.Diagnostics.Process.Start(System.Diagnostics.ProcessStartInfo)"/> does not ask. The crash stays
/// visible: standard error carries the exception, the exit code is the unhandled-exception code, and the runtime still
/// writes its event log entry. Rejected: switching Windows Error Reporting off in the registry (a machine setting, a
/// Global host effect); ending the sample with an exit code instead of the runtime's end on an unhandled exception
/// (changes the product's crash behavior to suit a test). Residual: Windows files no error report for a crash during
/// the run.</para>
/// <para>Linux and macOS show no such dialog: nothing to do there. Thread safety: reading and setting the mode are two
/// calls, so a change by another thread between them would be lost; the module initializer runs before any test code,
/// so nothing races it. Idempotent. Compiled into every test project through <c>Directory.Build.targets</c>, so names
/// are written in full (no file-local usings).</para>
/// <para>Sync: README.md § Build From Source (crash dialogs), docs/decisions/test-run-isolation.md (Decision, Enforced
/// in).</para>
/// </remarks>
/// <seealso cref="TestRunPriority"/>
public static partial class TestRunCrashDialogs
{
    #region Dialog switches

    /// <summary><c>SEM_FAILCRITICALERRORS</c>: no dialog for a critical error such as a drive that is not
    /// ready.</summary>
    private const uint _FailCriticalErrors = 0x0001;

    /// <summary><c>SEM_NOGPFAULTERRORBOX</c>: no application-error dialog when the process ends on an unhandled
    /// exception.</summary>
    private const uint _NoFaultErrorBox = 0x0002;

    /// <summary><c>SEM_NOOPENFILEERRORBOX</c>: no dialog when a file cannot be found while opening it.</summary>
    private const uint _NoOpenFileErrorBox = 0x8000;

    /// <summary>The three switches together; a process of the run has every one of them set.</summary>
    internal const uint Silent = _FailCriticalErrors | _NoFaultErrorBox | _NoOpenFileErrorBox;

    /// <summary>Switches the dialogs off as soon as the test assembly loads.</summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void SilenceAtLoad() => Silence();

    /// <summary>Adds <see cref="Silent"/> to the error mode of the current process, keeping the switches already set.
    /// Does nothing outside Windows.</summary>
    /// <remarks>Side effect: the processes this process starts from now on inherit the mode.</remarks>
    public static void Silence()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        _ = Win32.SetErrorMode(Silenced(Win32.GetErrorMode()));
    }

    /// <summary>An error mode with the dialogs switched off.</summary>
    /// <param name="mode">The current switches; any value.</param>
    /// <returns><paramref name="mode"/> with every switch of <see cref="Silent"/> added; no switch is
    /// removed.</returns>
    internal static uint Silenced(uint mode) => mode | Silent;

    /// <summary>The error mode of the current process.</summary>
    /// <returns>The <c>SEM_*</c> switches that are set.</returns>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static uint ErrorMode() => Win32.GetErrorMode();

    #endregion

    #region Windows interop

    /// <summary>The kernel32 calls that read and set the error mode; blittable signatures only.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static partial class Win32
    {
        /// <summary>Reads the error mode of the current process.</summary>
        /// <returns>The switches that are set.</returns>
        [System.Runtime.InteropServices.LibraryImport("kernel32.dll")]
        internal static partial uint GetErrorMode();

        /// <summary>Replaces the error mode of the current process.</summary>
        /// <param name="mode">The new switches.</param>
        /// <returns>The previous switches.</returns>
        [System.Runtime.InteropServices.LibraryImport("kernel32.dll")]
        internal static partial uint SetErrorMode(uint mode);
    }

    #endregion
}

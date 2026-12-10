// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Testing.TestRun;

/// <summary>One process the guard saw.</summary>
/// <param name="Parent">The parent process id; 0 when unknown.</param>
/// <param name="Image">The executable name without path, for example <c>MSBuild.exe</c>.</param>
public sealed record GuardProcess(int Parent, string Image);

/// <summary>One visible top-level window the guard saw.</summary>
/// <param name="ProcessId">The owning process.</param>
/// <param name="Title">The window title; empty when it has none.</param>
public sealed record GuardWindow(int ProcessId, string Title);

/// <summary>What the guard saw at one moment. Immutable.</summary>
/// <param name="Processes">Every process by id.</param>
/// <param name="VisibleWindows">Every visible top-level window.</param>
/// <param name="ForegroundProcessId">The process of the foreground window; 0 when there is none or the platform has
/// none.</param>
public sealed record GuardSnapshot(
    System.Collections.Generic.IReadOnlyDictionary<int, GuardProcess> Processes,
    System.Collections.Generic.IReadOnlyList<GuardWindow> VisibleWindows,
    int ForegroundProcessId)
{
    /// <summary>A snapshot without processes, windows, or foreground.</summary>
    public static GuardSnapshot Empty { get; } = new(new System.Collections.Generic.Dictionary<int, GuardProcess>(), [],
        0);
}

/// <summary>One way a test run touched the person's machine.</summary>
/// <param name="Kind"><c>window</c>, <c>foreground</c>, <c>build</c>, <c>clipboard</c>, <c>priority</c>, or
/// <c>guard</c> (the guard
/// itself could not look).</param>
/// <param name="ProcessId">The process at fault; 0 when none applies.</param>
/// <param name="Detail">What was seen: a window title, an image name, a sequence number, or an error.</param>
public sealed record GuardViolation(string Kind, int ProcessId, string Detail)
{
    /// <summary>The violation as one line of the failure message.</summary>
    /// <returns>For example <c>window "Sample Application" of process 4242</c>.</returns>
    public override string ToString() => global::InvariantStringHelper.InvariantText.Invariant(
        $"{Kind} \"{Detail}\" of process {ProcessId}");
}

/// <summary>A test touched the person's machine: it showed a window, took the foreground, changed the clipboard,
/// started a build, or
/// ran at normal priority. The message lists each violation.</summary>
/// <param name="message">The message.</param>
public sealed class RunGuardException(string message) : Exception(message);

/// <summary>The run guard: a sampler thread per test process and a check after every test, so a test that touches the
/// person's machine
/// fails by name instead of disturbing the person.</summary>
/// <remarks>
/// <para>The sampler looks every <see cref="_SampleInterval"/> at the process tree, the visible top-level windows, the
/// foreground window,
/// and the clipboard sequence number (Windows), and records each new violation once. <see cref="Check"/> runs after
/// every test and
/// throws <see cref="RunGuardException"/> with the violations recorded since the previous check; tests run in parallel,
/// so the failing
/// test is the next one to finish and the message names the process at fault. Release-gate tests (property <c>Gate</c>
/// =
/// <c>release</c>) show real windows by design: their check drops what it finds.</para>
/// <para>Thread safety: the sampler thread is the only writer of <see cref="_Pending"/> and <see cref="_Reported"/>,
/// under
/// <see cref="_Lock"/> (short sections, no I/O); <see cref="Check"/> swaps the pending list out under the same lock.
/// Counters use
/// <see cref="System.Threading.Interlocked"/>. Linux and macOS have no window, foreground, or clipboard check: only the
/// process tree
/// (/proc, libproc) and the priority (<see cref="Checks"/>).</para>
/// <para>Compiled into every test project through <c>Directory.Build.targets</c>, so names are written in full (no
/// file-local usings).
/// Sync: spec/tests/base.md TEST-BASE-TEST-RUN-NEUTRAL, TEST-BASE-TEST-RUN-GUARD.</para>
/// </remarks>
public static partial class RunGuard
{
    #region State

    /// <summary>The time between two samples; short enough to see a window that flashes for a second, cheap enough to
    /// run beside the
    /// tests (one window walk and one process snapshot).</summary>
    private static readonly TimeSpan _SampleInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>Images whose start inside the run means a build ran (MSBuild nodes and the compiler server).</summary>
    private static readonly string[] _BuildImages = ["MSBuild.exe", "MSBuild", "VBCSCompiler.exe", "VBCSCompiler"];

    /// <summary>Guards <see cref="_Pending"/>, <see cref="_Reported"/>, and <see cref="_LastClipboard"/>.</summary>
    private static readonly System.Threading.Lock _Lock = new();

    /// <summary>Violations recorded since the last <see cref="Check"/>.</summary>
    private static System.Collections.Generic.List<GuardViolation> _Pending = [];

    /// <summary>Every violation recorded in this process; a lasting window is reported once, not every
    /// sample.</summary>
    private static readonly System.Collections.Generic.HashSet<GuardViolation> _Reported = [];

    /// <summary>Completes with the first sample.</summary>
    private static readonly TaskCompletionSource _FirstSample = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The clipboard sequence number of the previous sample; 0 before the first.</summary>
    private static uint _LastClipboard;

    /// <summary>1 once <see cref="Start"/> started the sampler.</summary>
    private static int _Started;

    /// <summary>The samples taken so far.</summary>
    private static long _Samples;

    /// <summary>The violations recorded so far in this process.</summary>
    private static long _Violations;

    /// <summary>The samples taken so far in this process.</summary>
    public static long Samples => System.Threading.Interlocked.Read(ref _Samples);

    /// <summary>The violations recorded so far in this process, release-gate ones included.</summary>
    public static long Violations => System.Threading.Interlocked.Read(ref _Violations);

    /// <summary>Completes once the sampler took its first sample.</summary>
    public static Task FirstSample => _FirstSample.Task;

    #endregion

    #region Session hooks

    /// <summary>Lowers the priority (the order of session hooks is not defined) and starts the sampler thread once per
    /// process.</summary>
    [global::TUnit.Core.Before(global::TUnit.Core.HookType.TestSession)]
    public static void Start()
    {
        TestRunPriority.LowerPriority();
        if (System.Threading.Interlocked.Exchange(ref _Started, 1) != 0)
        {
            return;
        }

        // A background thread: it never keeps the test process alive, and it waits by design between samples.
        System.Threading.Thread sampler = new(_SampleLoop)
        {
            Name = "Run guard",
            IsBackground = true,
            Priority = System.Threading.ThreadPriority.BelowNormal,
        };
        sampler.Start();
    }

    /// <summary>Fails the finished test when the run touched the machine since the previous check.</summary>
    /// <param name="context">The finished test.</param>
    /// <exception cref="RunGuardException">A violation was recorded and the test is no release-gate test.</exception>
    [global::TUnit.Core.AfterEvery(global::TUnit.Core.HookType.Test)]
    public static void Check(global::TUnit.Core.TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        System.Collections.Generic.List<GuardViolation> found;
        lock (_Lock)
        {
            if (_Pending.Count == 0)
            {
                return;
            }

            found = _Pending;
            _Pending = [];
        }

        // A release-gate test shows a real window on purpose; what the run did meanwhile is dropped with it.
        if (_IsGateTest(context))
        {
            return;
        }

        throw new RunGuardException("The test run touched the person's machine: " + string.Join("; ", found));
    }

    /// <summary><see langword="true"/> when the test carries the property <c>Gate</c> = <c>release</c>.</summary>
    /// <param name="context">The test.</param>
    /// <returns>Whether it is a release-gate test.</returns>
    private static bool _IsGateTest(global::TUnit.Core.TestContext context) =>
        context.Metadata.TestDetails.CustomProperties.TryGetValue("Gate",
            out System.Collections.Generic.List<string>? values)
        && values is not null
        && System.Linq.Enumerable.Contains(values, "release", StringComparer.Ordinal);

    #endregion

    #region Detection

    /// <summary>The violations of one snapshot: windows, the foreground, and build processes of <paramref name="root"/>
    /// and its
    /// descendants. Processes outside that tree are never reported.</summary>
    /// <param name="snapshot">What was seen.</param>
    /// <param name="root">The test process.</param>
    /// <returns>The violations; empty when the run touched nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is null.</exception>
    /// <remarks>Parent ids form a cycle when the system reused an id; the walk stops at a process it already
    /// visited.</remarks>
    public static System.Collections.Generic.IReadOnlyList<GuardViolation> Find(GuardSnapshot snapshot, int root)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        System.Collections.Generic.Dictionary<int, bool> inRun = new() { [root] = true };
        System.Collections.Generic.List<GuardViolation> found = [];

        // Build processes below the test process.
        foreach (System.Collections.Generic.KeyValuePair<int, GuardProcess> process in snapshot.Processes)
        {
            if (_InRun(snapshot, process.Key, inRun) && System.Linq.Enumerable.Contains(_BuildImages, process.Value
                .Image, StringComparer.OrdinalIgnoreCase))
            {
                found.Add(new GuardViolation("build", process.Key, process.Value.Image));
            }
        }

        // Visible windows and the foreground of the run's processes.
        foreach (GuardWindow window in snapshot.VisibleWindows)
        {
            if (_InRun(snapshot, window.ProcessId, inRun))
            {
                found.Add(new GuardViolation("window", window.ProcessId, window.Title));
            }
        }

        if (snapshot.ForegroundProcessId != 0 && _InRun(snapshot, snapshot.ForegroundProcessId, inRun))
        {
            found.Add(new GuardViolation("foreground", snapshot.ForegroundProcessId, "foreground window"));
        }

        return found;
    }

    /// <summary>Whether a process really belongs to the run: its parent chain reaches <paramref name="root"/>, and
    /// every link holds
    /// (<paramref name="linkHolds"/>: the child started after its parent).</summary>
    /// <param name="snapshot">The snapshot.</param>
    /// <param name="processId">The process.</param>
    /// <param name="root">The test process.</param>
    /// <param name="linkHolds">Whether a recorded (child, parent) link is real.</param>
    /// <returns><see langword="true"/> when the process is the root or a real descendant.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> or <paramref name="linkHolds"/> is
    /// null.</exception>
    /// <remarks>Why: Windows reuses process ids, and a process keeps the id of a parent that ended long ago; when the
    /// test process
    /// or one of its children got that id, a stranger (another program's build server, a window of another application)
    /// looks like
    /// a descendant. A child started before its recorded parent cannot be its child. Checked only for a found
    /// violation, because the
    /// check opens each process of the chain.</remarks>
    public static bool IsInRun(GuardSnapshot snapshot, int processId, int root, Func<int, int, bool> linkHolds)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(linkHolds);
        System.Collections.Generic.HashSet<int> visited = [];
        int current = processId;
        while (current != root)
        {
            if (!visited.Add(current) || !snapshot.Processes.TryGetValue(current, out GuardProcess? process) || process
                .Parent == 0
                || !linkHolds(current, process.Parent))
            {
                return false;
            }

            current = process.Parent;
        }

        return true;
    }

    /// <summary>Whether a process started after its recorded parent (both still run).</summary>
    /// <param name="child">The child's id.</param>
    /// <param name="parent">The parent's id.</param>
    /// <returns><see langword="true"/> when both start times can be read and the child is the younger one.</returns>
    private static bool _StartedAfterParent(int child, int parent)
    {
        try
        {
            using System.Diagnostics.Process childProcess = System.Diagnostics.Process.GetProcessById(child);
            using System.Diagnostics.Process parentProcess = System.Diagnostics.Process.GetProcessById(parent);
            return childProcess.StartTime >= parentProcess.StartTime;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
            or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            // Ended meanwhile, or another user's process: no proof that it belongs to the run.
            return false;
        }
    }

    /// <summary>Whether a process is the root or below it; caches each answer for the walk of one snapshot.</summary>
    /// <param name="snapshot">The snapshot.</param>
    /// <param name="processId">The process.</param>
    /// <param name="inRun">The answers so far; holds the root as <see langword="true"/>.</param>
    /// <returns>Whether the process belongs to the run.</returns>
    private static bool _InRun(GuardSnapshot snapshot, int processId, System.Collections.Generic.Dictionary<int,
        bool> inRun)
    {
        System.Collections.Generic.HashSet<int> visited = [];
        System.Collections.Generic.List<int> chain = [];
        int current = processId;
        bool answer = false;

        // Walk up the parents until a known answer, an unknown process, or a process seen twice (a cycle of reused
        // ids).
        while (true)
        {
            if (inRun.TryGetValue(current, out bool known))
            {
                answer = known;
                break;
            }

            if (!visited.Add(current) || !snapshot.Processes.TryGetValue(current, out GuardProcess? process) || process
                .Parent == 0)
            {
                break;
            }

            chain.Add(current);
            current = process.Parent;
        }

        foreach (int walked in chain)
        {
            inRun[walked] = answer;
        }

        inRun.TryAdd(processId, answer);
        return answer;
    }

    #endregion

    #region Sampling

    /// <summary>Samples until the process ends, starting once this process holds its module slot so waiting test
    /// processes do not poll the OS process table and window tree.</summary>
    private static void _SampleLoop()
    {
        TestRunBudget.WaitForSlot();
        int root = Environment.ProcessId;
        while (true)
        {
            _SampleOnce(root);
            System.Threading.Interlocked.Increment(ref _Samples);
            _FirstSample.TrySetResult();
            System.Threading.Thread.Sleep(_SampleInterval);
        }
    }

    /// <summary>Takes one snapshot and records what is new.</summary>
    /// <param name="root">The test process.</param>
    private static void _SampleOnce(int root)
    {
        System.Collections.Generic.List<GuardViolation> found = [];
        try
        {
            GuardSnapshot snapshot = _Snapshot();
            // Find walks recorded parent ids; a reused id can make a stranger look like a descendant, so each finding
            // is confirmed.
            foreach (GuardViolation candidate in Find(snapshot, root))
            {
                if (IsInRun(snapshot, candidate.ProcessId, root, _StartedAfterParent))
                {
                    found.Add(candidate);
                }
            }

            if (OperatingSystem.IsWindows())
            {
                _CheckClipboard(snapshot, root, found);
            }

            using System.Diagnostics.Process self = System.Diagnostics.Process.GetCurrentProcess();
            if (self.PriorityClass != System.Diagnostics.ProcessPriorityClass.BelowNormal)
            {
                found.Add(new GuardViolation("priority", root, self.PriorityClass.ToString()));
            }
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or System.IO
            .IOException or UnauthorizedAccessException
            or InvalidOperationException)
        {
            // The guard could not look: say so once instead of passing silently.
            found.Add(new GuardViolation("guard", root, exception.Message));
        }

        _Record(found);
    }

    /// <summary>Records each violation not reported before.</summary>
    /// <param name="found">The violations of one sample.</param>
    private static void _Record(System.Collections.Generic.List<GuardViolation> found)
    {
        if (found.Count == 0)
        {
            return;
        }

        lock (_Lock)
        {
            foreach (GuardViolation violation in found)
            {
                if (_Reported.Add(violation))
                {
                    _Pending.Add(violation);
                    _Violations++;
                }
            }
        }
    }

    /// <summary>Adds a <c>clipboard</c> violation when the clipboard changed since the previous sample and a process of
    /// the run owns
    /// it now.</summary>
    /// <param name="snapshot">The snapshot of this sample.</param>
    /// <param name="root">The test process.</param>
    /// <param name="found">The violations of this sample.</param>
    /// <remarks>Why the owner check: the person keeps working during a run and copies too; only a change whose
    /// clipboard owner window
    /// belongs to the run is the run's. A writer that owns no window (owner 0) cannot be told apart and is not
    /// reported.</remarks>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void _CheckClipboard(GuardSnapshot snapshot, int root,
        System.Collections.Generic.List<GuardViolation> found)
    {
        uint sequence = Win32.GetClipboardSequenceNumber();
        uint previous;
        lock (_Lock)
        {
            previous = _LastClipboard;
            _LastClipboard = sequence;
        }

        // The first sample only learns the number.
        if (previous == 0 || previous == sequence)
        {
            return;
        }

        nint owner = Win32.GetClipboardOwner();
        if (owner == 0)
        {
            return;
        }

        _ = Win32.GetWindowThreadProcessId(owner, out uint ownerProcess);
        if (IsInRun(snapshot, (int)ownerProcess, root, _StartedAfterParent))
        {
            found.Add(new GuardViolation("clipboard", (int)ownerProcess, sequence.ToString(System.Globalization.CultureInfo
                .InvariantCulture)));
        }
    }

    /// <summary>The snapshot of this system: Windows with windows and foreground, macOS and Linux the process tree
    /// only.</summary>
    /// <returns>The snapshot.</returns>
    /// <exception cref="InvalidOperationException">The system offers no process table the guard can read.</exception>
    private static GuardSnapshot _Snapshot()
    {
        if (OperatingSystem.IsWindows())
        {
            return _WindowsSnapshot();
        }

        if (OperatingSystem.IsMacOS())
        {
            return _MacSnapshot();
        }

        return _ProcSnapshot();
    }

    /// <summary>The process tree from <c>/proc</c> (Linux); no windows, no foreground.</summary>
    /// <returns>The snapshot.</returns>
    /// <exception cref="InvalidOperationException"><c>/proc</c> is missing: the guard cannot look, and says so (a
    /// <c>guard</c>
    /// violation) instead of passing silently.</exception>
    private static GuardSnapshot _ProcSnapshot()
    {
        System.Collections.Generic.Dictionary<int, GuardProcess> processes = [];
        if (!System.IO.Directory.Exists("/proc"))
        {
            throw new InvalidOperationException("The run guard found no /proc and cannot see the processes of the run.");
        }

        foreach (string folder in System.IO.Directory.EnumerateDirectories("/proc"))
        {
            if (!int.TryParse(System.IO.Path.GetFileName(folder), System.Globalization.NumberStyles.None, System
                .Globalization.CultureInfo.InvariantCulture,
                out int id))
            {
                continue;
            }

            try
            {
                // stat is "pid (comm) state ppid …"; comm may hold spaces and parentheses, so the parent follows the
                // last ')'.
                string stat = System.IO.File.ReadAllText(System.IO.Path.Combine(folder, "stat"));
                int open = stat.IndexOf('(', StringComparison.Ordinal);
                int close = stat.LastIndexOf(')');
                string[] rest = stat[(close + 2)..].Split(' ', 3);
                if (open > 0 && close > open && rest.Length >= 2
                    && int.TryParse(rest[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo
                        .InvariantCulture, out int parent))
                {
                    processes[id] = new GuardProcess(parent, stat[(open + 1)..close]);
                }
            }
            catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException)
            {
                // The process ended between the listing and the read, or belongs to another user: it is not part of the
                // run.
            }
        }

        return new GuardSnapshot(processes, [], 0);
    }

    /// <summary>The process tree from libproc (macOS); no windows, no foreground.</summary>
    /// <returns>The snapshot.</returns>
    /// <exception cref="InvalidOperationException">libproc listed no process.</exception>
    /// <remarks>Not verified on a Mac in this repository's runs; the layout follows <c>struct proc_bsdinfo</c> of
    /// <c>sys/proc_info.h</c>, and a record of another size is skipped, so a changed layout shows as missing processes,
    /// never
    /// as wrong parents.</remarks>
    [System.Runtime.Versioning.SupportedOSPlatform("macos")]
    private static GuardSnapshot _MacSnapshot()
    {
        // The list grows while it is read: retry with more room until the answer fits.
        int[] ids = new int[4096];
        int count;
        while ((count = MacOs.proc_listallpids(ref ids[0], ids.Length * sizeof(int))) >= ids.Length)
        {
            ids = new int[ids.Length * 2];
        }

        if (count <= 0)
        {
            throw new InvalidOperationException("The run guard got no process list from libproc.");
        }

        System.Collections.Generic.Dictionary<int, GuardProcess> processes = [];
        Span<byte> info = stackalloc byte[MacOs.BsdInfoSize];
        foreach (int id in ids.AsSpan(0, count))
        {
            // PROC_PIDTBSDINFO: pbi_ppid at byte 16, pbi_comm (16 bytes, zero-terminated) at byte 48. Another user's or
            // an ended process
            // returns 0 bytes and is not part of the run.
            if (MacOs.proc_pidinfo(id, MacOs.BsdInfoFlavor, 0, ref info[0], info.Length) != info.Length)
            {
                continue;
            }

            int parent = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(info[16..]);
            ReadOnlySpan<byte> comm = info.Slice(48, 16);
            int end = comm.IndexOf((byte)0);
            processes[id] = new GuardProcess(parent, System.Text.Encoding.UTF8.GetString(end < 0
                ? comm
                : comm[..end]));
        }

        return new GuardSnapshot(processes, [], 0);
    }

    /// <summary>The process tree, the visible top-level windows, and the foreground process (Windows).</summary>
    /// <returns>The snapshot.</returns>
    /// <exception cref="System.ComponentModel.Win32Exception">The process snapshot could not be taken.</exception>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static GuardSnapshot _WindowsSnapshot()
    {
        System.Collections.Generic.Dictionary<int, GuardProcess> processes = Win32.Processes();
        System.Collections.Generic.List<GuardWindow> windows = [];
        Span<ushort> title = stackalloc ushort[256];

        // Every top-level window, without a callback: FindWindowExW walks them in z-order.
        for (nint window = Win32.FindWindowExW(0, 0, 0, 0); window != 0; window = Win32.FindWindowExW(0, window, 0, 0))
        {
            if (!_IsShownOnScreen(window))
            {
                continue;
            }

            _ = Win32.GetWindowThreadProcessId(window, out uint owner);
            int length = Win32.GetWindowTextW(window, ref System.Runtime.InteropServices.MemoryMarshal.GetReference(
                title), title.Length);
            string text = new(System.Runtime.InteropServices.MemoryMarshal.Cast<ushort, char>(title[..Math.Clamp(length,
                0, title.Length)]));
            windows.Add(new GuardWindow((int)owner, text));
        }

        nint foreground = Win32.GetForegroundWindow();
        uint foregroundOwner = 0;
        if (foreground != 0)
        {
            _ = Win32.GetWindowThreadProcessId(foreground, out foregroundOwner);
        }

        return new GuardSnapshot(processes, windows, (int)foregroundOwner);
    }

    /// <summary>Whether a top-level window actually paints on the user's screen: <c>WS_VISIBLE</c>, non-empty bounds
    /// (unless iconic),
    /// and not cloaked by DWM. Headless Chromium/Edge creates zero-size or cloaked <c>WS_VISIBLE</c> helper HWNDs with
    /// an empty title
    /// that never show on screen.</summary>
    /// <param name="window">The top-level window handle.</param>
    /// <returns><see langword="true"/> when a person can see the window (or its minimized taskbar button).</returns>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool _IsShownOnScreen(nint window)
    {
        if (Win32.IsWindowVisible(window) == 0)
        {
            return false;
        }

        if (Win32.DwmGetWindowAttribute(window, Win32.DwmwaCloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
        {
            return false;
        }

        if (Win32.IsIconic(window) == 0
            && (Win32.GetWindowRect(window, out Win32.Rect rect) == 0 || rect.Right <= rect.Left || rect.Bottom <= rect
                .Top))
        {
            return false;
        }

        return true;
    }

    #endregion

    #region Windows interop

    /// <summary>The user32 and kernel32 calls of the guard; blittable signatures only.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static partial class Win32
    {
        /// <summary><c>TH32CS_SNAPPROCESS</c>.</summary>
        private const uint _SnapProcess = 0x2;

        /// <summary><c>DWMWA_CLOAKED</c>.</summary>
        internal const int DwmwaCloaked = 14;

        /// <summary><c>RECT</c>.</summary>
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        internal struct Rect
        {
            /// <summary>The left edge in screen coordinates.</summary>
            public int Left;

            /// <summary>The top edge in screen coordinates.</summary>
            public int Top;

            /// <summary>The right edge in screen coordinates.</summary>
            public int Right;

            /// <summary>The bottom edge in screen coordinates.</summary>
            public int Bottom;
        }

        /// <summary>Every process with its parent and image name.</summary>
        /// <returns>The processes by id.</returns>
        /// <exception cref="System.ComponentModel.Win32Exception">The snapshot could not be taken.</exception>
        public static System.Collections.Generic.Dictionary<int, GuardProcess> Processes()
        {
            nint snapshot = CreateToolhelp32Snapshot(_SnapProcess, 0);
            if (snapshot == -1)
            {
                throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal
                    .GetLastPInvokeError());
            }

            try
            {
                System.Collections.Generic.Dictionary<int, GuardProcess> processes = [];
                ProcessEntry entry = new() { Size = (uint)System.Runtime.InteropServices.Marshal
                    .SizeOf<ProcessEntry>() };
                for (int more = Process32FirstW(snapshot, ref entry); more != 0; more = Process32NextW(snapshot,
                    ref entry))
                {
                    ReadOnlySpan<ushort> name = entry.ExeFile;
                    int end = name.IndexOf((ushort)0);
                    ReadOnlySpan<ushort> used = end < 0
                        ? name
                        : name[..end];
                    processes[(int)entry.ProcessId] = new GuardProcess((int)entry.ParentProcessId,
                        new string(System.Runtime.InteropServices.MemoryMarshal.Cast<ushort, char>(used)));
                }

                return processes;
            }
            finally
            {
                _ = CloseHandle(snapshot);
            }
        }

        /// <summary><c>PROCESSENTRY32W</c>.</summary>
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        public struct ProcessEntry
        {
            /// <summary>The size of this structure in bytes.</summary>
            public uint Size;

            /// <summary>Unused.</summary>
            public uint Usage;

            /// <summary>The process id.</summary>
            public uint ProcessId;

            /// <summary>Unused.</summary>
            public nuint DefaultHeapId;

            /// <summary>Unused.</summary>
            public uint ModuleId;

            /// <summary>The thread count.</summary>
            public uint Threads;

            /// <summary>The parent process id.</summary>
            public uint ParentProcessId;

            /// <summary>The base priority.</summary>
            public int PriorityClassBase;

            /// <summary>Unused.</summary>
            public uint Flags;

            /// <summary>The executable name, UTF-16, zero-terminated.</summary>
            public ExeName ExeFile;
        }

        /// <summary>260 UTF-16 code units (<c>MAX_PATH</c>).</summary>
        [System.Runtime.CompilerServices.InlineArray(260)]
        public struct ExeName
        {
            /// <summary>The first element.</summary>
            private ushort _Element;
        }

        [System.Runtime.InteropServices.LibraryImport("kernel32.dll", SetLastError = true)]
        internal static partial nint CreateToolhelp32Snapshot(uint flags, uint processId);

        [System.Runtime.InteropServices.LibraryImport("kernel32.dll")]
        internal static partial int Process32FirstW(nint snapshot, ref ProcessEntry entry);

        [System.Runtime.InteropServices.LibraryImport("kernel32.dll")]
        internal static partial int Process32NextW(nint snapshot, ref ProcessEntry entry);

        [System.Runtime.InteropServices.LibraryImport("kernel32.dll")]
        internal static partial int CloseHandle(nint handle);

        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        internal static partial nint FindWindowExW(nint parent, nint after, nint className, nint title);

        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        internal static partial int IsWindowVisible(nint window);

        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        internal static partial int IsIconic(nint window);

        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        internal static partial int GetWindowRect(nint window, out Rect rect);

        [System.Runtime.InteropServices.LibraryImport("dwmapi.dll")]
        internal static partial int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);

        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        internal static partial uint GetWindowThreadProcessId(nint window, out uint processId);

        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        internal static partial int GetWindowTextW(nint window, ref ushort buffer, int max);

        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        internal static partial nint GetForegroundWindow();

        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        internal static partial uint GetClipboardSequenceNumber();

        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        internal static partial nint GetClipboardOwner();
    }

    #endregion

    #region macOS interop

    /// <summary>The libproc calls of the guard on macOS; blittable signatures only.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("macos")]
    private static partial class MacOs
    {
        /// <summary><c>PROC_PIDTBSDINFO</c>.</summary>
        public const int BsdInfoFlavor = 3;

        /// <summary>The size of <c>struct proc_bsdinfo</c> in bytes (format fact of <c>sys/proc_info.h</c>).</summary>
        public const int BsdInfoSize = 136;

        /// <summary>Lists the process ids into <paramref name="buffer"/>.</summary>
        /// <param name="buffer">The first element of the id array.</param>
        /// <param name="bufferSize">The array size in bytes.</param>
        /// <returns>The ids listed; at most the array length.</returns>
        [System.Runtime.InteropServices.LibraryImport("libproc")]
        internal static partial int proc_listallpids(ref int buffer, int bufferSize);

        /// <summary>Reads one information record of a process.</summary>
        /// <param name="pid">The process.</param>
        /// <param name="flavor">The record kind.</param>
        /// <param name="arg">Unused for the BSD record.</param>
        /// <param name="buffer">The first byte of the record buffer.</param>
        /// <param name="bufferSize">The buffer size in bytes.</param>
        /// <returns>The bytes written; 0 on failure.</returns>
        [System.Runtime.InteropServices.LibraryImport("libproc")]
        internal static partial int proc_pidinfo(int pid, int flavor, ulong arg, ref byte buffer, int bufferSize);
    }

    #endregion

    #region What the guard checks

    /// <summary>The checks of the guard on this system, for the run's documentation and its test.</summary>
    /// <remarks>Linux and macOS have no window, foreground, or clipboard check: no interface works for every display
    /// server
    /// there (decision record docs/decisions/test-run-isolation.md). Sync: README.md § Build From Source.</remarks>
    public static System.Collections.Generic.IReadOnlyList<string> Checks { get; } = OperatingSystem.IsWindows()
        ? ["window", "foreground", "clipboard", "build", "priority"]
        : ["build", "priority"];

    #endregion
}

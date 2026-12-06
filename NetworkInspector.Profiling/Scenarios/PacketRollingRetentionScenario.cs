// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Profiling.Scenarios;

/// <summary>Parses fresh mixed frames and keeps a moving window of ten thousand packets across iterations.</summary>
internal sealed class PacketRollingRetentionScenario : IProfilingScenario
{
    #region Capture and retention window

    /// <summary>Number of most recent fresh packets kept alive in the rolling FIFO window.</summary>
    private const int _Window = 10_000;

    /// <summary>Per-packet parse latency histogram collected over the timed phase.</summary>
    private readonly PacketLatency _Latency = new();

    /// <summary>Ring buffer retaining the live packet window.</summary>
    private Packet?[] _Kept = [];

    /// <summary>Pre-built sample frames cycled across parses.</summary>
    private Frame[] _Frames = [];

    /// <summary>Protocol stack created in <see cref="Setup"/> and disposed in <see cref="Cleanup"/>.</summary>
    private Stack? _Stack;

    /// <summary>Next dense packet identifier to parse.</summary>
    private int _Next;

    /// <summary>Current write slot in <see cref="_Kept"/>.</summary>
    private int _Slot;

    /// <summary>Last observed Gen0 collection count used to detect new GC snapshots.</summary>
    private int _LastCollection;

    /// <summary>Whether pause recording is active (true during the timed phase).</summary>
    private bool _Timed;

    /// <summary>Highest GC memory-info index already recorded.</summary>
    private long _LastGcIndex;

    /// <summary>Count of GC indices skipped between consecutive snapshots.</summary>
    private long _Unobserved;

    /// <summary>Recorded GC pause pairs during the timed phase.</summary>
    private readonly List<(long Index, TimeSpan First, TimeSpan Second)> _Pauses = new(4096);

    /// <inheritdoc/>
    public string Name => "packet-rolling-retention";

    /// <inheritdoc/>
    public string Description => "Fresh Build packets with a rolling 10,000-packet retention window and natural collections.";

    /// <inheritdoc/>
    public string WorkUnitName => "packets";

    /// <inheritdoc/>
    public long WorkUnitsPerIteration => 256;

    /// <inheritdoc/>
    public TimeSpan Duration => TimeSpan.FromSeconds(20);

    /// <inheritdoc/>
    public void Setup()
    {
        _Stack = StackHelper.CreateFullStack();
        _Frames = SampleFrames.CreateExportMix(65_536, _Stack);
        _Kept = new Packet[_Window];
        _Next = 0;
        _Slot = 0;
        _Timed = false;
        _Pauses.Clear();
    }

    /// <inheritdoc/>
    public void BeginTimedPhase()
    {
        _Latency.Reset();
        _LastCollection = GC.CollectionCount(0);
        _LastGcIndex = GC.GetGCMemoryInfo().Index;
        _Unobserved = 0;
        _Timed = true;
    }

    /// <inheritdoc/>
    public void Run()
    {
        ParseOptions options = new();
        for (int i = 0; i < WorkUnitsPerIteration; i++)
        {
            long start = Stopwatch.GetTimestamp();
            Stack stack = _Stack!; // Invariant: Setup initializes _Stack before Run.
            if (!Packet.TryParse(_Next, stack, _Frames[_Next % _Frames.Length], in options, out Packet? packet,
                out ParseFailure failure))
            {
                throw new InvalidOperationException(failure.ToString());
            }

            _Kept[_Slot] = packet;
            _Slot = (_Slot + 1) % _Window;
            _Next++;
            _Latency.Record(Stopwatch.GetTimestamp() - start);
            if (_Timed && GC.CollectionCount(0) != _LastCollection)
            {
                _RecordCollection();
            }
        }
    }

    /// <summary>Reads pause durations only after a collection. Index gaps expose collections the runtime snapshot could
    /// not distinguish.</summary>
    private void _RecordCollection()
    {
        _LastCollection = GC.CollectionCount(0);
        GCMemoryInfo info = GC.GetGCMemoryInfo();
        if (info.Index > _LastGcIndex)
        {
            _Unobserved += info.Index - _LastGcIndex - 1;
            _LastGcIndex = info.Index;
            _Pauses.Add((info.Index, info.PauseDurations[0], info.PauseDurations[1]));
        }
    }

    /// <summary>Measures what the live packet window retains after timing, while the stack and frames stay
    /// reachable.</summary>
    public double RetainedBytesPerUnit
    {
        get
        {
            long before = GC.GetTotalMemory(forceFullCollection: true);
            Array.Clear(_Kept);
            long after = GC.GetTotalMemory(forceFullCollection: true);
            return (before - after) / (double)Math.Min(_Next, _Window);
        }
    }

    /// <inheritdoc/>
    public void Cleanup()
    {
        Console.WriteLine(Invariant($"Latency fresh packet (us): p95={_Latency.Percentile(0.95):F2}, p99={_Latency.Percentile(0.99):F2}."));
        double maximum = 0;
        foreach ((long index, TimeSpan first, TimeSpan second) in _Pauses)
        {
            maximum = Math.Max(maximum, Math.Max(first.TotalMilliseconds, second.TotalMilliseconds));
            Console.WriteLine(Invariant($"Pauses gc={index} ms={first.TotalMilliseconds:F4},{second.TotalMilliseconds:F4}"));
        }

        Console.WriteLine(Invariant($"Pauses max_ms={maximum:F4} missing_gc_snapshots={_Unobserved}"));
        _Kept = [];
        _Frames = [];
        _Stack?.Dispose();
        _Stack = null;
    }

    #endregion
}

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Profiling.Scenarios;

/// <summary>Compares simultaneous materializing walks of one sealed packet with a serial walk of the same
/// replay.</summary>
internal sealed class PacketSharedReadersScenario(int readerCount) : IProfilingScenario, IDisposable
{
    #region Corpus and workers

    /// <summary>The source frame, top-level child ordinals with deferred children, and the serial checksum for this
    /// replay.</summary>
    private sealed record Sample(int Id, Frame Frame, int[] Deferred, int Checksum);

    /// <summary>Pre-screened replay frames that each contain at least two deferred top-level containers.</summary>
    private readonly List<Sample> _Samples = [];

    /// <summary>End-to-end per-packet barrier rendezvous latency histogram on the producer thread.</summary>
    private readonly PacketLatency _Latency = new();

    /// <summary>Per-worker latency histograms for the first materializing open step.</summary>
    private readonly PacketLatency[] _OpenLatency = [.. Enumerable.Range(0, readerCount).Select(static _ =>
        new PacketLatency())];

    /// <summary>Per-worker latency histograms for the steady post-materialization DFS walk.</summary>
    private readonly PacketLatency[] _WalkLatency = [.. Enumerable.Range(0, readerCount).Select(static _ =>
        new PacketLatency())];

    /// <summary>Dedicated reader worker threads synchronized via <see cref="_Barrier"/>.</summary>
    private Thread[] _Workers = [];

    /// <summary>Protocol stack shared across the producer and reader workers.</summary>
    private Stack? _Stack;

    /// <summary>Two-phase rendezvous barrier coordinating packet publication and verification.</summary>
    private Barrier? _Barrier;

    /// <summary>Sample currently published to the worker threads for this iteration.</summary>
    private Sample? _Sample;

    /// <summary>Sealed packet currently shared across all reader threads for this iteration.</summary>
    private Packet? _Packet;

    /// <summary>First verification failure observed by any worker thread, if any.</summary>
    private Exception? _Failure;

    /// <summary>Next index into <see cref="_Samples"/>.</summary>
    private int _Index;

    /// <summary>Shutdown flag observed by workers after waking from the start barrier.</summary>
    private bool _Stop;

    /// <inheritdoc/>
    public string Name => Invariant($"packet-shared-readers-{readerCount}");

    /// <inheritdoc/>
    public string Description => "Fresh sealed replays and concurrent first-open plus DFS walks. Throughput includes parsing and worker rendezvous.";

    /// <inheritdoc/>
    public long WorkUnitsPerIteration => 1;

    /// <inheritdoc/>
    public string WorkUnitName => "packets";

    /// <inheritdoc/>
    public void Setup()
    {
        _Stack = StackHelper.CreateFullStack();
        Frame[] frames = SampleFrames.CreateExportMix(4_096, _Stack);
        for (int id = 0; id < frames.Length; id++)
        {
            // Prime replay state first. Only actual top-level lazy containers qualify for the contention measurement.
            _ = _Parse(id, frames[id]);
            Packet probe = _Parse(id, frames[id]);
            List<int> deferred = [];
            int ordinal = 0;
            foreach (Field field in probe.RootField().Children(materialize: false))
            {
                if (field.ChildCount(materialize: false) != field.ChildCount(materialize: true))
                {
                    deferred.Add(ordinal);
                }

                ordinal++;
            }

            if (deferred.Count >= 2)
            {
                _Samples.Add(new Sample(id, frames[id], [.. deferred], _Checksum(probe)));
            }
        }

        if (_Samples.Count == 0)
        {
            throw new InvalidOperationException("No frame with two deferred top-level containers.");
        }

        _Index = 0;
        _Stop = false;
        _Barrier = new Barrier(readerCount + 1);
        _Workers = new Thread[readerCount];
        for (int i = 0; i < readerCount; i++)
        {
            int index = i;
            _Workers[i] = new Thread(() => _Read(index))
            {
                IsBackground = true,
                Name = Invariant($"packet-shared-reader-{index}"),
                CurrentCulture = CultureInfo.InvariantCulture,
                CurrentUICulture = CultureInfo.InvariantCulture,
            };
            _Workers[i].Start();
        }
    }

    /// <inheritdoc/>
    public void BeginTimedPhase()
    {
        _Latency.Reset();
        for (int i = 0; i < readerCount; i++)
        {
            _WalkLatency[i].Reset();
            _OpenLatency[i].Reset();
        }
    }

    /// <inheritdoc/>
    public void Run()
    {
        long start = Stopwatch.GetTimestamp();
        _Sample = _Samples[_Index];
        _Index = (_Index + 1) % _Samples.Count;
        _Packet = _Parse(_Sample.Id, _Sample.Frame);
        _Barrier!
            // Releases readers after publishing packet and checksum.
            .SignalAndWait(); // Invariant: Setup initializes _Barrier before Run.
        _Barrier.SignalAndWait();
        _Latency.Record(Stopwatch.GetTimestamp() - start);
        if (_Failure is not null)
        {
            throw new InvalidOperationException("Shared packet checksum verification failed.", _Failure);
        }
    }

    /// <summary>Reads the writer's published packet at the start barrier and reports any failure at the completion
    /// barrier.</summary>
    private void _Read(int index)
    {
        Barrier barrier = _Barrier!; // Invariant: Setup assigns _Barrier before starting worker threads.
        while (true)
        {
            barrier.SignalAndWait();
            if (_Stop)
            {
                return;
            }

            try
            {
                Sample sample = _Sample!; // Invariant: Run assigns _Sample before signalling the start barrier.
                Packet packet = _Packet!; // Invariant: Run assigns _Packet before signalling the start barrier.
                int ordinal = 0;
                int target = index;
                long start = Stopwatch.GetTimestamp();
                foreach (Field field in packet.RootField().Children(materialize: false))
                {
                    if (target < sample.Deferred.Length && ordinal == sample.Deferred[target])
                    {
                        _ = field.ChildCount(materialize: true);
                        target += readerCount;
                    }

                    ordinal++;
                }

                long opened = Stopwatch.GetTimestamp();
                if (index < sample.Deferred.Length)
                {
                    _OpenLatency[index].Record(opened - start);
                }

                int checksum = _Checksum(packet);
                long warm = Stopwatch.GetTimestamp();
                int steady = _Checksum(packet);
                _WalkLatency[index].Record(Stopwatch.GetTimestamp() - warm);
                if (checksum != sample.Checksum || steady != sample.Checksum)
                {
                    throw new InvalidOperationException(
                        Invariant($"Frame {sample.Id}, reader {index}: expected {sample.Checksum}, observed {checksum}, steady {steady}."));
                }
            }
            catch (Exception ex)
            {
                _ = Interlocked.CompareExchange(ref _Failure, ex, null);
            }

            barrier.SignalAndWait();
        }
    }

    /// <summary>Hashes field identity and contents in walk order, independent of physical slot allocation
    /// order.</summary>
    private static int _Checksum(Packet packet)
    {
        HashCode hash = new();
        foreach (Field field in packet.IterFieldsDfs(materialize: true))
        {
            hash.Add(field.FieldId);
            hash.Add(field.Value.Data);
        }

        return hash.ToHashCode();
    }

    /// <summary>Creates a fresh sealed Build packet with its original dense packet id.</summary>
    private Packet _Parse(int id, Frame frame)
    {
        if (!Packet.TryParse(id, _Stack!, frame, new(), out Packet? packet,
            out ParseFailure failure)) // Invariant: Setup initializes _Stack before _Parse.
        {
            throw new InvalidOperationException(failure.ToString());
        }

        return packet;
    }

    /// <inheritdoc/>
    public void Cleanup()
    {
        if (_Workers.Length > 0)
        {
            Console.WriteLine(Invariant($"Latency packet (us): p95={_Latency.Percentile(0.95):F2}, p99={_Latency.Percentile(0.99):F2}."));
            for (int i = 0; i < readerCount; i++)
            {
                Console.WriteLine(Invariant(
                    $"Latency reader {i} open p95/p99 us={_OpenLatency[i].Percentile(0.95):F2}/{_OpenLatency[i].Percentile(0.99):F2}, ")
                    + Invariant($"steady walk p95/p99 us={_WalkLatency[i].Percentile(0.95):F2}/{_WalkLatency[i].Percentile(0.99):F2}."));
            }

            if (_Failure is null)
            {
                Console.WriteLine("All reader checksums matched the serial reference.");
            }
        }

        Dispose();
    }

    /// <summary>Releases parked readers before disposing the shared packet's stack.</summary>
    public void Dispose()
    {
        if (_Barrier is not null)
        {
            _Stop = true;
            _Barrier.SignalAndWait();
            foreach (Thread worker in _Workers)
            {
                worker.Join();
            }

            _Barrier.Dispose();
            _Barrier = null;
        }

        _Workers = [];
        _Samples.Clear();
        _Stack?.Dispose();
        _Stack = null;
        _Packet = null;
        _Sample = null;
        _Failure = null;
    }

    #endregion
}

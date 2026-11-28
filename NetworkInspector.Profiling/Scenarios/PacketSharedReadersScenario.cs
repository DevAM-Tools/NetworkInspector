// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Profiling.Scenarios;

/// <summary>Compares simultaneous materializing walks of one sealed packet with a serial walk of the same replay.</summary>
internal sealed class PacketSharedReadersScenario(int readerCount) : IProfilingScenario, IDisposable
{
    #region Corpus and workers

    /// <summary>The source frame, top-level child ordinals with deferred children, and the serial checksum for this replay.</summary>
    private sealed record Sample(int Id, Frame Frame, int[] Deferred, int Checksum);

    private readonly List<Sample> _Samples = [];
    private readonly PacketLatency _Latency = new();
    private readonly PacketLatency[] _OpenLatency = [.. Enumerable.Range(0, readerCount).Select(static _ => new PacketLatency())];
    private readonly PacketLatency[] _WalkLatency = [.. Enumerable.Range(0, readerCount).Select(static _ => new PacketLatency())];
    private Thread[] _Workers = [];
    private Stack? _Stack;
    private Barrier? _Barrier;
    private Sample? _Sample;
    private Packet? _Packet;
    private Exception? _Failure;
    private int _Index;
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
            _Workers[i] = new Thread(() => _Read(index)) { IsBackground = true };
            _Workers[i].Start();
        }
    }

    /// <inheritdoc/>
    public void BeginTimedPhase()
    {
        _Latency.Reset();
        foreach (PacketLatency latency in _WalkLatency.Concat(_OpenLatency))
        {
            latency.Reset();
        }
    }

    /// <inheritdoc/>
    public void Run()
    {
        long start = Stopwatch.GetTimestamp();
        _Sample = _Samples[_Index];
        _Index = (_Index + 1) % _Samples.Count;
        _Packet = _Parse(_Sample.Id, _Sample.Frame);
        _Barrier!.SignalAndWait(); // Releases the readers after publishing the fresh packet and expected checksum.
        _Barrier.SignalAndWait();
        _Latency.Record(Stopwatch.GetTimestamp() - start);
        if (_Failure is not null)
        {
            throw new InvalidOperationException("Shared packet checksum verification failed.", _Failure);
        }
    }

    /// <summary>Reads the writer's published packet at the start barrier and reports any failure at the completion barrier.</summary>
    private void _Read(int index)
    {
        Barrier barrier = _Barrier!;
        while (true)
        {
            barrier.SignalAndWait();
            if (_Stop)
            {
                return;
            }

            try
            {
                Sample sample = _Sample!;
                Packet packet = _Packet!;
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

    /// <summary>Hashes field identity and contents in walk order, independent of physical slot allocation order.</summary>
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
        if (!Packet.TryParse(id, _Stack!, frame, new(), out Packet? packet, out ParseFailure failure))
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
                Console.WriteLine(Invariant($"Latency reader {i} open p95/p99 us={_OpenLatency[i].Percentile(0.95):F2}/{_OpenLatency[i].Percentile(0.99):F2}, ")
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

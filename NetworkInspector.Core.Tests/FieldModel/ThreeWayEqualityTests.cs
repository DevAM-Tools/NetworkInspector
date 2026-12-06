// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Tests.FieldModel;

/// <summary>Checks the complete ordered observer stream in both tree modes and independently reads every cache payload
/// row.</summary>
internal sealed class ThreeWayEqualityTests
{
    #region Frame corpus

    /// <summary>Representative frames from the common Core test builders, plus an HTTP request with header and body
    /// text.</summary>
    public static IEnumerable<(string Name, ReadOnlyMemory<byte> Data, LinkType Link)> Frames()
    {
        yield return ("udp4", FrameBuilders.GenerateStaticUdpFrame(), LinkType.Ethernet);
        yield return ("udp6", FrameBuilders.GenerateStaticUdpIpv6Frame(), LinkType.Ethernet);
        yield return ("tcp", FrameBuilders.Generate_TcpSynFrame(), LinkType.Ethernet);
        yield return ("dns-query", FrameBuilders.GenerateDnsQueryFrame(), LinkType.Ethernet);
        yield return ("dns-response", FrameBuilders.GenerateDnsResponseFrame(), LinkType.Ethernet);
        yield return ("tls-client", FrameBuilders.GenerateTlsClientHelloFrame(), LinkType.Ethernet);
        yield return ("tls-server", FrameBuilders.GenerateTlsServerHelloFrame(), LinkType.Ethernet);
        yield return ("http", FrameBuilders.GenerateTcpDataFrame(
            54321, 80, 1, 1, "GET /page HTTP/1.1\r\nHost: example.org\r\n\r\n"u8.ToArray()), LinkType.Ethernet);
        yield return ("someip", FrameBuilders.GenerateSomeIpFrame(), LinkType.Ethernet);
        yield return ("can", FrameBuilders.GenerateCanFrame(), LinkType.CanSocketcan);
        yield return ("can-fd", FrameBuilders.GenerateCanFdFrame(), LinkType.CanSocketcan);
    }

    #endregion

    #region Compared outputs

    private sealed record Visit(FieldId Id, FieldValue Value, LazyString Text)
    {
        /// <summary>Forces display strings after parse completion, so a formatter sees its final state.</summary>
        internal (FieldId, FieldValueData, string?, string?) Snapshot() =>
            (Id, Value.Data, Text.AsString, Value.CustomRepresentation.AsString);
    }

    private sealed class Recorder : IFieldObserver
    {
        internal List<Visit> Visits { get; } = [];

        /// <inheritdoc/>
        public void BeginPacket(PacketId id, Timestamp timestamp) => Visits.Clear();

        /// <inheritdoc/>
        public void OnField(in FieldVisit visit) => Visits.Add(new(visit.FieldId, visit.Value, visit.CustomText));

        /// <inheritdoc/>
        public void EndPacket(PacketId id, bool complete)
        {
            if (!complete)
            {
                throw new InvalidOperationException("Observer did not receive a complete frame.");
            }
        }
    }

    [Test]
    [Category("Slow")]
    [MethodDataSource(nameof(Frames))]
    public async Task BuildSkipAndCacheAgree(string name, ReadOnlyMemory<byte> data, LinkType link)
    {
        using Stack build = _Stack();
        using Stack skip = _Stack();
        using Stack cached = _Stack();
        Recorder stored = new();
        Recorder streamed = new();
        _Parse(build, link, data, new(FieldTreeMode.Build, observers: _Observe(stored)));
        _Parse(skip, link, data, new(FieldTreeMode.Skip, observers: _Observe(streamed)));
        await Assert.That(streamed.Visits.Select(static v => v.Snapshot()))
            .IsEquivalentTo(stored.Visits.Select(static v => v.Snapshot()), CollectionOrdering.Matching);

        ValueCache cache = new(cached, [], options: new ValueCacheBuildOptions
        {
            RecordAllFields = true, RecordContainerPresence = true, DefaultCaptureMode = ValueCaptureMode
                .AllOccurrences, ChunkShift = 4,
        });
        _Parse(cached, link, data, new(FieldTreeMode.Skip, cache: cache));
        Dictionary<FieldId, List<Visit>> expected = streamed.Visits.GroupBy(static v => v.Id).ToDictionary(static g => g
            .Key, static g => g.ToList());
        // The cache explicitly records root presence. The observer contract starts with the first real append.
        expected.Add(cached.RootFieldId, [new Visit(cached.RootFieldId, FieldValue.None, default)]);
        foreach (ValueCacheSeries series in cache.Series)
        {
            if (!expected.Remove(series.FieldId, out List<Visit>? visits))
            {
                throw new InvalidOperationException(Invariant($"{name}: unexpected cache field {cached.GetField(series.FieldId)!.Name}."));
            }

            await Assert.That(series.Count).IsEqualTo(visits.Count);
            for (int row = 0; row < series.Count; row++)
            {
                await Assert.That(series.GetPacketId(row)).IsEqualTo(0);
                // Presence series encode every occurrence as a zero byte, even when a container carries dissector
                // input.
                FieldValueData value = series.FieldType == FieldType.None
                    ? FieldValueData.None
                    : visits[row].Value.Data;
                await Assert.That(_Read(series, row)).IsEqualTo(value);
            }
        }

        await Assert.That(expected.Count).IsEqualTo(0);
        await Assert.That(stored.Visits.Count).IsGreaterThan(0);
    }

    /// <summary>Decodes the typed cache representation independently of the observer values.</summary>
    private static FieldValueData _Read(ValueCacheSeries series, int row) => series switch
    {
        ValueCacheSeries<byte> b when series.FieldType == FieldType.None && b.GetValue(row) == 0 => FieldValueData.None,
        ValueCacheSeries<byte> b when series.FieldType == FieldType.Bool => FieldValueData.NewBool(b.GetValue(row)
            != 0),
        ValueCacheSeries<byte[]> bytes => FieldValueData.NewBytes(bytes.GetValue(row)),
        ValueCacheSeries<string> text => FieldValueData.NewString(text.GetValue(row)),
        ValueCacheSeries<double> d => FieldValueData.NewF64(d.GetValue(row)),
        ValueCacheSeries<long> l when series.FieldType == FieldType.Timestamp => FieldValueData.NewTimestamp(new(l
            .GetValue(row))),
        ValueCacheSeries<long> l => FieldValueData.NewI64(l.GetValue(row)),
        ValueCacheSeries<ulong> u when series.FieldType == FieldType.MacAddress => FieldValueData.NewMacAddress(new(u
            .GetValue(row))),
        ValueCacheSeries<ulong> u when series.FieldType == FieldType.Eui64 => FieldValueData.NewEui64(new(u.GetValue(
            row))),
        ValueCacheSeries<ulong> u => FieldValueData.NewU64(u.GetValue(row)),
        ValueCacheSeries<uint> ip => FieldValueData.NewIPv4(new(ip.GetValue(row))),
        ValueCacheSeries<IPv6Address> ip => FieldValueData.NewIPv6(ip.GetValue(row)),
        ValueCacheSeries<Uuid> uuid => FieldValueData.NewUuid(uuid.GetValue(row)),
        _ => throw new InvalidOperationException(Invariant($"Unexpected cache column {series.FieldType}.")),
    };

    /// <summary>Requests all lazy contents and display strings.</summary>
    private static ParseObserver[] _Observe(Recorder recorder) =>
        [new() { Observer = recorder, Watch = FieldWatch.All, DisplayText = FieldWatch.All }];

    /// <summary>Creates independent first-parse state for a mode.</summary>
    private static Stack _Stack()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        builder.RegisterStandardProtocols();
        return builder.Build();
    }

    /// <summary>Parses the same bytes, time, id and link type into each independent registry.</summary>
    private static void _Parse(Stack stack, LinkType link, ReadOnlyMemory<byte> data, in ParseOptions options)
    {
        Frame frame = Frame.Create(0, Timestamp.FromSecs(1), data, link, FrameInterfaceId.Invalid, stack
            .FrameInterfaceRegistry).Value;
        if (!Packet.TryParse(0, stack, frame, options, out _, out ParseFailure failure))
        {
            throw new InvalidOperationException(failure.ToString());
        }
    }

    #endregion
}

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Profiling.Measurement;

/// <summary>Streams exact per-frame tree, observer and cache results. Each view has independent protocol and replay
/// state.</summary>
internal static class FieldDigestWriter
{
    #region Capture processing

    /// <summary>Writes one deterministic UTF-8 digest for all pcap and pcapng files in ordinal filename
    /// order.</summary>
    internal static int Run(string directory, string output)
    {
        if (!Directory.Exists(directory))
        {
            Console.Error.WriteLine(Invariant($"Capture directory not found: {directory}"));
            return 1;
        }

        string[] paths = [.. Directory.EnumerateFiles(directory)
            .Where(static path => Path.GetExtension(path).ToLowerInvariant() is ".pcap" or ".pcapng")
            .Order(StringComparer.Ordinal)];
        if (paths.Length == 0 || paths.Any(path => Path.GetFullPath(path).Equals(Path.GetFullPath(output),
            StringComparison.OrdinalIgnoreCase)))
        {
            Console.Error.WriteLine("The digest needs capture inputs and a separate output path.");
            return 1;
        }

        // A failed source, observer or writer must never leave a partial digest at the comparison path.
        string temporary = Invariant($"{output}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (StreamWriter writer = new(temporary, false, new UTF8Encoding(false)))
            {
                writer.NewLine = "\n";
                foreach (string path in paths)
                {
                    _WriteCapture(writer, path);
                }
            }

            File.Move(temporary, output, overwrite: true);
            return 0;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Advances three independent source/stack pairs together so interface metadata and first-parse effects
    /// agree.</summary>
    private static void _WriteCapture(TextWriter writer, string path)
    {
        using Stack tree = StackHelper.CreateFullStack();
        using Stack observed = StackHelper.CreateFullStack();
        using Stack cached = StackHelper.CreateFullStack();
        using PcapngSource treeSource = _Open(path, tree);
        using PcapngSource observerSource = _Open(path, observed);
        using PcapngSource cacheSource = _Open(path, cached);

        DigestObserver observer = new();
        ParseOptions watch = new(fieldTree: FieldTreeMode.Skip, observers: new ParseObserver[]
        {
            new() { Observer = observer, Watch = FieldWatch.All, DisplayText = FieldWatch.All },
        });
        ReadOnlySpan<NetworkInspector.Core.Infos.FieldInfo> registeredFields = cached.Fields.Span;
        ValueCacheFieldConfig[] configs = new ValueCacheFieldConfig[registeredFields.Length];
        for (int i = 0; i < registeredFields.Length; i++)
        {
            configs[i] = new ValueCacheFieldConfig(
                registeredFields[i].Id,
                ValueCaptureMode.AllOccurrences,
                RecordCustomText: true,
                RecordCustomRepresentation: true);
        }

        ValueCache cache = new(cached, configs, options: new ValueCacheBuildOptions
        {
            RecordAllFields = true, RecordContainerPresence = true, DefaultCaptureMode = ValueCaptureMode
                .AllOccurrences, ChunkShift = 4,
        });
        ParseOptions record = new(fieldTree: FieldTreeMode.Skip, cache: cache);
        int[] nextRows = new int[cache.Series.Count];
        string[] roles = _BuildSeriesRoles(cache);
        writer.WriteLine(Invariant($"# capture {Path.GetFileName(path)}"));

        int id = 0;
        while (treeSource.NextFrame() is Frame frame)
        {
            Packet packet = _Parse(tree, id, frame, new());
            _WriteTree(writer, id, packet);
            if (observerSource.NextFrame() is not Frame observerFrame || cacheSource
                .NextFrame() is not Frame cacheFrame)
            {
                throw new InvalidDataException(Invariant($"Capture ended early at frame {id} in {path}."));
            }

            _ = _Parse(observed, id, observerFrame, watch);
            observer.Write(writer, observed, id);
            _ = _Parse(cached, id, cacheFrame, record);
            if (cache.Series.Count != nextRows.Length)
            {
                Array.Resize(ref nextRows, cache.Series.Count);
                roles = _BuildSeriesRoles(cache);
            }

            _WriteCache(writer, cached, cache, nextRows, roles, id);
            id++;
        }

        if (treeSource.HasErrors || observerSource.HasErrors || cacheSource.HasErrors
            || observerSource.NextFrame() is not null || cacheSource.NextFrame() is not null)
        {
            throw new InvalidDataException(Invariant($"Incomplete scan of {path}."));
        }
    }

    /// <summary>Starts a streaming capture on its own registry.</summary>
    private static PcapngSource _Open(string path, Stack stack)
    {
        PcapngSource source = PcapngSource.Open(path);
        try
        {
            source.Start(stack.FrameInterfaceRegistry.RegisterSource(source), stack.FrameInterfaceRegistry);
            return source;
        }
        catch
        {
            source.Dispose();
            throw;
        }
    }

    /// <summary>Raises a diagnostic on a refused parse so a missing frame cannot compare equal.</summary>
    private static Packet _Parse(Stack stack, int id, Frame frame, in ParseOptions options)
    {
        if (!Packet.TryParse(id, stack, frame, in options, out Packet? packet, out ParseFailure failure))
        {
            throw new InvalidDataException(Invariant($"Frame {id}: {failure}"));
        }

        return packet;
    }

    #endregion

    #region Tree and value encoding

    /// <summary>Writes the complete tree in DFS order, identifying siblings by position in the parent's child
    /// list.</summary>
    private static void _WriteTree(TextWriter writer, int id, Packet packet)
    {
        packet.MaterializeAll();
        writer.WriteLine(Invariant($"f {id} tree errors={packet.ErrorCount} count={packet.FieldCount(false)}"));
        Dictionary<Field, (string Path, int Depth, int Children)> positions = [];
        foreach (Field field in packet.IterFieldsDfs(materialize: true))
        {
            string name = field.FieldInfo!
                .Name; // Invariant: every field in a parsed packet belongs to a registered FieldId on its stack.
            string path = name;
            int depth = 0;
            if (field.TryGetParent(out Field parent))
            {
                (string parentPath, int parentDepth, int ordinal) = positions.GetValueOrDefault(parent);
                path = Invariant($"{parentPath}/{name}[{ordinal}]");
                positions[parent] = (parentPath, parentDepth, ordinal + 1);
                depth = parentDepth + 1;
            }

            positions.Add(field, (path, depth, 0));
            ref readonly FieldValue value = ref field.Value;
            writer.WriteLine(Invariant($"t {depth} {path} {value.Type} {_Encode(value.Data)} | text={_Text(field.CustomText)}")
                + Invariant($" | repr={_Text(value.CustomRepresentation)}"));
        }
    }

    /// <summary>Quotes literal strings so missing text, formatter failures, delimiters and embedded line breaks remain
    /// distinguishable.</summary>
    private static string _Quote(string value) => System.Text.Json.JsonSerializer.Serialize(value);

    /// <summary>Resolves deferred text only after parsing.</summary>
    private static string _Text(in LazyString value) => value.IsNull
        ? "-"
        : value.TryGetString(out string text)
            ? _Quote(text)
            : "!error";

    /// <summary>Encodes binary values and floating-point bits without truncation or loss of NaN payloads.</summary>
    private static string _Encode(in FieldValueData data) => data.Type switch
    {
        FieldType.Bytes when data.TryGetAsBytes(out ReadOnlyMemory<byte> bytes) => Convert.ToHexStringLower(bytes.Span),
        FieldType.F64 when data.TryGetAsF64(out double number) => Invariant(
            $"{BitConverter.DoubleToUInt64Bits(number):x16}"),
        FieldType.String => data.TryGetAsString(out string text, out _)
            ? _Quote(text)
            : "!error",
        FieldType.Timestamp when data.TryGetAsTimestamp(out Timestamp time) => Invariant($"{time.AsNanos}"),
        _ => data.ToString(null, CultureInfo.InvariantCulture),
    };

    #endregion

    #region Value-cache series

    /// <summary>Precomputes the <c>value</c> / <c>text</c> / <c>repr</c> role label for every series in
    /// <paramref name="cache"/>.</summary>
    /// <param name="cache">Value cache whose series list is indexed.</param>
    /// <returns>Array aligned with <see cref="ValueCache.Series"/>.</returns>
    private static string[] _BuildSeriesRoles(ValueCache cache)
    {
        string[] roles = new string[cache.Series.Count];
        for (int i = 0; i < roles.Length; i++)
        {
            ValueCacheSeries series = cache.Series[i];
            if (cache.TryGetCustomTextSeries(series.FieldId, out ValueCacheSeries<string>? text) && ReferenceEquals(
                series, text))
            {
                roles[i] = "text";
            }
            else if (cache.TryGetCustomRepresentationSeries(series.FieldId, out ValueCacheSeries<string>? repr)
                && ReferenceEquals(series, repr))
            {
                roles[i] = "repr";
            }
            else
            {
                roles[i] = "value";
            }
        }

        return roles;
    }

    /// <summary>Writes newly appended rows of each payload, text and representation series in published
    /// order.</summary>
    private static void _WriteCache(TextWriter writer, Stack stack, ValueCache cache, int[] nextRows, string[] roles,
        int id)
    {
        writer.WriteLine(Invariant($"f {id} cache"));
        for (int i = 0; i < cache.Series.Count; i++)
        {
            ValueCacheSeries series = cache.Series[i];
            int count = series.Count;
            if (nextRows[i] == count)
            {
                continue;
            }

            string fieldName = stack.GetField(series.FieldId)!
                .Name; // Invariant: every cache series belongs to a registered FieldId on stack.
            string role = roles[i];
            for (int row = nextRows[i]; row < count; row++)
            {
                if (series.GetPacketId(row) != id)
                {
                    throw new InvalidDataException(Invariant($"Unexpected cache packet id in frame {id}, series {i}, row {row}."));
                }

                writer.WriteLine(Invariant($"c {fieldName} {row} {role} {series.FieldType} {_Row(series, row)}"));
            }

            nextRows[i] = count;
        }
    }

    /// <summary>Reads each concrete column at its declared storage width.</summary>
    private static string _Row(ValueCacheSeries series, int row) => series switch
    {
        ValueCacheSeries<byte[]> bytes => Convert.ToHexStringLower(bytes.GetValue(row)),
        ValueCacheSeries<string> text => _Quote(text.GetValue(row)),
        ValueCacheSeries<double> number => Invariant($"{BitConverter.DoubleToUInt64Bits(number.GetValue(row)):x16}"),
        ValueCacheSeries<long> signed => Invariant($"{signed.GetValue(row)}"),
        ValueCacheSeries<ulong> unsigned => Invariant($"{unsigned.GetValue(row)}"),
        ValueCacheSeries<uint> ipv4 => Invariant($"{ipv4.GetValue(row)}"),
        ValueCacheSeries<byte> flag => Invariant($"{flag.GetValue(row)}"),
        ValueCacheSeries<IPv6Address> ipv6 => Invariant($"{ipv6.GetValue(row)}"),
        ValueCacheSeries<Uuid> uuid => Invariant($"{uuid.GetValue(row)}"),
        _ => throw new InvalidDataException(Invariant($"Unknown series type {series.GetType()}.")),
    };

    #endregion

    #region Observer output

    /// <summary>Copies visits in creation order and evaluates deferred strings only after the parse finishes.</summary>
    private sealed class DigestObserver : IFieldObserver
    {
        /// <summary>Captured field visits for the current packet.</summary>
        private readonly List<(FieldId Field, FieldValue Value, LazyString Text)> _Visits = [];

        /// <summary>Completion flag reported to <see cref="EndPacket"/>.</summary>
        private bool _Complete;

        /// <inheritdoc/>
        public void BeginPacket(PacketId id, Timestamp timestamp)
        {
            _Visits.Clear();
            _Complete = false;
        }

        /// <inheritdoc/>
        public void OnField(in FieldVisit visit) => _Visits.Add((visit.FieldId, visit.Value, visit.CustomText));

        /// <inheritdoc/>
        public void EndPacket(PacketId id, bool complete) => _Complete = complete;

        /// <summary>Writes all observed values including the parse completion flag.</summary>
        internal void Write(TextWriter writer, Stack stack, int id)
        {
            writer.WriteLine(Invariant($"f {id} observer complete={_Complete}"));
            foreach ((FieldId field, FieldValue value, LazyString text) in _Visits)
            {
                string fieldName = stack.GetField(field)!
                    .Name; // Invariant: every emitted visit references a registered FieldId on stack.
                writer.WriteLine(Invariant($"o {fieldName} {value.Type} {_Encode(value.Data)} | text={_Text(text)}")
                    + Invariant($" | repr={_Text(value.CustomRepresentation)}"));
            }
        }
    }

    #endregion
}

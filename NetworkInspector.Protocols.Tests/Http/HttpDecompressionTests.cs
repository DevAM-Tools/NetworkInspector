// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using EagerIndex = NetworkInspector.Protocols.Tests.Index.EagerIndexGroupRegistrationTests;
using BoundedDecompressor = NetworkInspector.Protocols.Helpers.BoundedDecompressor;
using DecompressionStatus = NetworkInspector.Protocols.Helpers.DecompressionStatus;

namespace NetworkInspector.Protocols.Tests;

/// <summary>
/// Tests for the bounded decompression of HTTP/1 bodies (<c>http.max_decompressed_bytes</c>) and for the shared
/// <c>BoundedDecompressor</c>.
/// </summary>
internal sealed class HttpDecompressionTests
{
    private const string _LimitSetting = "http.max_decompressed_bytes";

    private static byte[] _Gzip(byte[] plain)
    {
        using MemoryStream output = new();
        using (GZipStream gzip = new(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            gzip.Write(plain);
        }

        return output.ToArray();
    }

    private static byte[] _GzipResponse(byte[] plain, string contentType = "application/octet-stream")
    {
        byte[] compressed = _Gzip(plain);
        byte[] head = Encoding.ASCII.GetBytes(
            Invariant($"HTTP/1.1 200 OK\r\nContent-Type: {contentType}\r\nContent-Encoding: gzip\r\nContent-Length: {compressed.Length}\r\n\r\n"));
        return HttpHardeningTests.BuildHttpFrame([.. head, .. compressed]);
    }

    #region Setting

    [Test]
    public async Task SettingHasSecureDefaultAndRange()
    {
        SettingsManager? captured = null;
        using Stack stack = ProtocolTestHelper.BuildStack(settings => captured = settings);

        Setting? setting = captured?.GetSetting(_LimitSetting);

        await Assert.That(setting).IsNotNull();
        await Assert.That(setting!.Value.TryGetAsU64(out ulong value)).IsTrue();
        await Assert.That(value).IsEqualTo(64UL * 1024 * 1024);
        await Assert.That(setting.MinValue!.Value.TryGetAsU64(out ulong min) && min == 1024).IsTrue();
        await Assert.That(setting.MaxValue!.Value.TryGetAsU64(out ulong max) && max == 128UL * 1024 * 1024 * 1024)
            .IsTrue();
    }

    [Test]
    [Arguments(1023UL)]
    [Arguments(0UL)]
    [Arguments(137438953473UL)]
    public async Task SettingOutOfRangeIsRejectedWithTheRange(ulong rejected)
    {
        SettingsManager? captured = null;
        using Stack stack = ProtocolTestHelper.BuildStack(settings => captured = settings);
        Setting setting = captured!.GetSetting(_LimitSetting)!;

        bool valid = setting.TryValidate(SettingValue.U64(rejected), out SettingProblem? problem);

        await Assert.That(valid).IsFalse();
        await Assert.That(problem!.ToString()).Contains("1024").And.Contains("137438953472");
    }

    [Test]
    [Arguments(1024UL)]
    [Arguments(137438953472UL)]
    public async Task SettingBoundariesAreAccepted(ulong accepted)
    {
        SettingsManager? captured = null;
        using Stack stack = ProtocolTestHelper.BuildStack(settings => captured = settings);
        Setting setting = captured!.GetSetting(_LimitSetting)!;

        bool valid = setting.TryValidate(SettingValue.U64(accepted), out _);

        await Assert.That(valid).IsTrue();
    }

    #endregion

    #region Behavior at the limit

    [Test]
    public async Task GzipBodyWithinTheLimitIsDecoded()
    {
        byte[] plain = Encoding.ASCII.GetBytes(new string('a', 4000));

        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(_GzipResponse(plain));
        using (stack)
        {
            await LazyRegistrationProbe.Check(packet, typeof(HttpProtocol), LazyRegistrationProbe.State.DecodedHttp);
            await ProtocolTestHelper.AssertBytesField(stack, packet, "http.payload.decoded", plain).ConfigureAwait(false);
            await ProtocolTestHelper.AssertFieldNotPresent(stack, packet, "http.error.decompress_limit").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task GzipBodyOverTheLimitIsNotDecodedAndNamesTheSetting()
    {
        byte[] plain = new byte[200_000];
        byte[] frame = _GzipResponse(plain);

        using Stack stack = ProtocolTestHelper.BuildStackWithSettings((_LimitSetting, SettingValue.U64(1024)));
        Packet packet = ProtocolTestHelper.ParseFrame(stack, frame, 0, Timestamp.FromMillis(0));

        await ProtocolTestHelper.AssertFieldNotPresent(stack, packet, "http.payload.decoded").ConfigureAwait(false);
        await ProtocolTestHelper.AssertFieldExists(stack, packet, "http.payload").ConfigureAwait(false);
        await ProtocolTestHelper.AssertFieldExists(stack, packet, "http.error.decompress_limit").ConfigureAwait(false);
        await ProtocolTestHelper.AssertStringFieldContains(stack, packet, "http.error.decompress_limit", _LimitSetting).ConfigureAwait(false);
    }

    [Test]
    public async Task GzipBodyOfExactlyTheLimitIsDecoded()
    {
        byte[] plain = new byte[1024];
        byte[] frame = _GzipResponse(plain);

        using Stack stack = ProtocolTestHelper.BuildStackWithSettings((_LimitSetting, SettingValue.U64(1024)));
        Packet packet = ProtocolTestHelper.ParseFrame(stack, frame, 0, Timestamp.FromMillis(0));

        await ProtocolTestHelper.AssertBytesField(stack, packet, "http.payload.decoded", plain).ConfigureAwait(false);
    }

    [Test]
    public async Task GzipBodyOneByteOverTheLimitIsNotDecoded()
    {
        byte[] frame = _GzipResponse(new byte[1025]);

        using Stack stack = ProtocolTestHelper.BuildStackWithSettings((_LimitSetting, SettingValue.U64(1024)));
        Packet packet = ProtocolTestHelper.ParseFrame(stack, frame, 0, Timestamp.FromMillis(0));

        await ProtocolTestHelper.AssertFieldNotPresent(stack, packet, "http.payload.decoded").ConfigureAwait(false);
        await ProtocolTestHelper.AssertFieldExists(stack, packet, "http.error.decompress_limit").ConfigureAwait(false);
    }

    [Test]
    public async Task LimitErrorIsRecordedInTheEagerIndex()
    {
        byte[] frame = _GzipResponse(new byte[200_000]);

        await EagerIndex.AssertAllEmittedFieldGroupsRecordedEagerly(frame, (_LimitSetting, SettingValue.U64(1024)))
            .ConfigureAwait(false);
    }

    [Test]
    public async Task CorruptGzipBodyIsNotDecodedAndHasNoLimitError()
    {
        byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Encoding: gzip\r\nContent-Length: 6\r\n\r\n");
        byte[] frame = HttpHardeningTests.BuildHttpFrame([.. head, 1, 2, 3, 4, 5, 6]);

        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertFieldNotPresent(stack, packet, "http.payload.decoded").ConfigureAwait(false);
            await ProtocolTestHelper.AssertFieldNotPresent(stack, packet, "http.error.decompress_limit").ConfigureAwait(false);
        }
    }

    #endregion

    #region BoundedDecompressor

    [Test]
    public async Task BoundedDecompressorStopsAtTheLimitWithoutReadingEverything()
    {
        // A stream that would produce a huge amount of data: the decompressor must stop long before the end.
        using EndlessStream endless = new();

        DecompressionStatus status = BoundedDecompressor.TryDecompress(endless, 100_000,
            out ReadOnlyMemory<byte> output);

        await Assert.That(status).IsEqualTo(DecompressionStatus.LimitExceeded);
        await Assert.That(output.Length).IsEqualTo(0);
        await Assert.That(endless.TotalRead < 100_000 + (32 * 1024)).IsTrue();
    }

    [Test]
    public async Task BoundedDecompressorAcceptsEmptyOutput()
    {
        using MemoryStream empty = new();

        DecompressionStatus status = BoundedDecompressor.TryDecompress(empty, 10, out ReadOnlyMemory<byte> output);

        await Assert.That(status).IsEqualTo(DecompressionStatus.Succeeded);
        await Assert.That(output.Length).IsEqualTo(0);
    }

    [Test]
    public async Task BoundedDecompressorRejectsNullStream()
    {
        await Assert.That(() => BoundedDecompressor.TryDecompress(null!, 10, out _)).Throws<ArgumentNullException>();
    }

    private sealed class EndlessStream : Stream
    {
        public long TotalRead { get; private set; }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            TotalRead += count;
            return count;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    #endregion

    #region Body decoding in every parse mode

    /// <summary>
    /// A 64 KiB gzip response with <c>Content-Type: application/octet-stream</c> (no body decoder) is decoded and bound
    /// as
    /// one more buffer in every parse mode: Skip without index or <c>http.details</c> consumer, Skip with an index, and
    /// Build.
    /// The buffer list, and with it every later effect layer key of the packet, therefore does not depend on the mode.
    /// </summary>
    /// <param name="mode">The field tree mode of the parse.</param>
    /// <param name="indexed">Whether the parse records into a <see cref="PacketIndex"/>.</param>
    [Test]
    [Arguments(FieldTreeMode.Skip, false)]
    [Arguments(FieldTreeMode.Skip, true)]
    [Arguments(FieldTreeMode.Build, false)]
    public async Task UndispatchedGzipBodyIsBoundInEveryParseMode(FieldTreeMode mode, bool indexed)
    {
        byte[] plain = new byte[64 * 1024];
        for (int i = 0; i < plain.Length; i++)
        {
            plain[i] = (byte)((i * 31) + 7);
        }
        byte[] rawFrame = _GzipResponse(plain, "application/octet-stream");
        using Stack stack = ProtocolTestHelper.BuildStack();
        ProtocolId httpId = stack.GetProtocolId("http")!.Value; // Invariant: standard stack registers http.
        byte[] httpPayload = rawFrame[(14 + 20 + 20)..];
        Frame frame = Frame.Create(
            0,
            Timestamp.FromMillis(0),
            httpPayload,
            LinkType.Ethernet,
            FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;
        PacketIndex? index = indexed
            ? new PacketIndex(stack)
            : null;
        ParseOptions options = new(mode, index: index, firstProtocol: httpId);

        bool parsed = Packet.TryParse(0, stack, frame, in options, out Packet? packet, out ParseFailure failure);

        await Assert.That(parsed).IsTrue();
        await Assert.That(failure).IsEqualTo(ParseFailure.None);
        await Assert.That(packet!.BufferCount).IsEqualTo(
            2); // Invariant: parsed is true; the frame and the decoded body.
        await Assert.That(ProtocolTestHelper.BufferBytes(packet, 1).AsSpan().SequenceEqual(plain)).IsTrue()
            .Because("the bound buffer holds the decoded body");
    }

    /// <summary>
    /// Two responses in one TCP segment, the first with an undispatched gzip body. The first parse runs in Skip mode
    /// without
    /// index or consumers, and the replay builds the field tree, as opening a packet after an ingest does. The replay
    /// binds
    /// the same buffers in the same order: the second response stays at the buffer index it had on the first parse, so
    /// an
    /// effect recorded for a layer behind the body is found again under the same layer key.
    /// </summary>
    [Test]
    public async Task ReplayInBuildModeBindsTheSameBuffersAsASkipFirstParse()
    {
        byte[] plain = new byte[4 * 1024];
        for (int i = 0; i < plain.Length; i++)
        {
            plain[i] = (byte)(i ^ 0x3C);
        }
        byte[] compressed = _Gzip(plain);
        byte[] firstResponse =
        [
            .. Encoding.ASCII.GetBytes(
                "HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Encoding: gzip\r\n"
                + Invariant($"Content-Length: {compressed.Length}\r\n\r\n")),
            .. compressed,
        ];
        byte[] secondResponse = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nContent-Length: 5\r\n\r\nHello");
        byte[] frameBytes = HttpHardeningTests.BuildHttpFrame([.. firstResponse, .. secondResponse]);
        using Stack stack = ProtocolTestHelper.BuildStack();
        Frame frame = Frame.Create(
            0, Timestamp.FromMillis(0), frameBytes, LinkType.Ethernet, FrameInterfaceId.Invalid, stack
                .FrameInterfaceRegistry).Value;
        ParseOptions ingest = new(FieldTreeMode.Skip);
        bool ingested = Packet.TryParse(0, stack, frame, in ingest, out Packet? first, out ParseFailure ingestFailure);
        await Assert.That(ingested).IsTrue();
        await Assert.That(ingestFailure).IsEqualTo(ParseFailure.None);
        int firstCount = first!.BufferCount; // Invariant: ingested is true.
        byte[][] firstBuffers = new byte[firstCount][];
        for (int i = 0; i < firstCount; i++)
        {
            firstBuffers[i] = ProtocolTestHelper.BufferBytes(first, i);
        }

        Packet replay = ProtocolTestHelper.ParseFrame(stack, frameBytes, 0, Timestamp.FromMillis(0));

        await Assert.That(firstCount).IsEqualTo(4)
            .Because("frame, first response, its decoded body, second response");
        await Assert.That(firstBuffers[2].AsSpan().SequenceEqual(plain)).IsTrue();
        await Assert.That(replay.BufferCount).IsEqualTo(firstCount);
        for (int i = 0; i < firstCount; i++)
        {
            await Assert.That(ProtocolTestHelper.BufferBytes(replay, i).AsSpan().SequenceEqual(firstBuffers[i]))
                .IsTrue()
                .Because(Invariant($"buffer {i} of the replay equals the Skip first parse"));
        }
        await ProtocolTestHelper.AssertFieldNotPresent(stack, replay, "packet.error").ConfigureAwait(false);
    }

    /// <summary>
    /// Verifies that opening <c>http.details</c> in <see cref="FieldTreeMode.Build"/> produces the exact 64 KiB decoded
    /// payload,
    /// that an indexed <see cref="FieldTreeMode.Skip"/> parse records decode-derived groups and binds the decoded
    /// buffer as
    /// every mode does, and that nested <see cref="FieldTreeMode.Skip"/> expansion shows the body that Parse decoded.
    /// </summary>
    [Test]
    public async Task OpenedHttpDetailsAndIndexedOrNestedSkipAgreeOnDecodedBody()
    {
        byte[] plain = new byte[64 * 1024];
        for (int i = 0; i < plain.Length; i++)
        {
            plain[i] = (byte)(i ^ 0x5A);
        }
        byte[] compressed = _Gzip(plain);
        byte[] httpBytes =
        [
            .. Encoding.ASCII.GetBytes(
                Invariant($"HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Encoding: gzip\r\nConnection: keep-alive\r\nContent-Length: {compressed.Length}\r\n\r\n")),
            .. compressed,
        ];
        byte[] frameBytes = HttpHardeningTests.BuildHttpFrame(httpBytes);

        (Stack buildStack, Packet buildPacket) = ProtocolTestHelper.BuildAndParse(frameBytes);
        using (buildStack)
        {
            await ProtocolTestHelper.AssertBytesField(buildStack, buildPacket, "http.payload", compressed).ConfigureAwait(false);
            await ProtocolTestHelper.AssertBytesField(buildStack, buildPacket, "http.payload.decoded", plain).ConfigureAwait(false);
        }

        using Stack indexStack = ProtocolTestHelper.BuildStack();
        ProtocolId httpId = indexStack.GetProtocolId("http")!.Value; // Invariant: standard stack registers http.
        Frame httpFrame = Frame.Create(
            0,
            Timestamp.FromMillis(0),
            httpBytes,
            LinkType.Ethernet,
            FrameInterfaceId.Invalid,
            indexStack.FrameInterfaceRegistry).Value;
        PacketIndex index = new(indexStack);
        ParseOptions indexedSkip = new(FieldTreeMode.Skip, index: index, firstProtocol: httpId);
        bool indexedOk = Packet.TryParse(0, indexStack, httpFrame, in indexedSkip, out Packet? indexedPacket,
            out ParseFailure indexedFailure);

        await Assert.That(indexedOk).IsTrue();
        await Assert.That(indexedFailure).IsEqualTo(ParseFailure.None);
        await Assert.That(indexedPacket!.BufferCount).IsEqualTo(
            2); // Invariant: indexedOk is true; the body is bound in every mode.
        await Assert.That(index.GroupCardinality(indexStack.GetIndexGroupId("http.payload")!.Value)).IsEqualTo(
            1L); // Invariant: group exists.
        await Assert.That(index.GroupCardinality(indexStack.GetIndexGroupId("http.payload.decoded")!.Value)).IsEqualTo(
            1L); // Invariant: group exists.
        await Assert.That(index.GroupCardinality(indexStack.GetIndexGroupId("http.connection")!.Value)).IsEqualTo(
            1L); // Invariant: group exists.

        // An outer lazy container watched in Skip mode expands HTTP nested without matching
        // WantsFieldContents(http.details)
        // during Parse. Parse decodes the body anyway, so the details populator shows the decoded bytes without
        // decoding.
        using SettingsManager nestedSettings = new();
        StackBuilder builder = new(nestedSettings, new FrameInterfaceRegistry());
        builder.RegisterFairProfilingProtocols();
        HttpProtocol httpInstance = new();
        ProtocolId nestedHttpId = builder.RegisterProtocol(httpInstance);
        httpInstance.RegisterFields(builder, nestedHttpId);
        NestedLazyHttpWrapper wrapper = new() { HttpProtocolInstance = httpInstance };
        ProtocolId wrapperId = builder.RegisterProtocol(
            wrapper,
            (b, p, _) => wrapper.ContainerFieldId = b.RegisterField(p, "nestedwrap.box", "Box", FieldType.None));
        using Stack nestedStack = builder.Build();
        FieldId boxId = wrapper.ContainerFieldId;
        FieldId decodedId = nestedStack.GetFieldId("http.payload.decoded")!.Value; // Invariant: standard stack registers field.
        DecodedBytesObserver collector = new(decodedId);
        ParseObserver observer = new()
        {
            Observer = collector,
            Watch = FieldWatch.Only(nestedStack, boxId, decodedId),
        };
        Frame wrappedFrame = Frame.Create(
            0,
            Timestamp.FromMillis(0),
            httpBytes,
            LinkType.Ethernet,
            FrameInterfaceId.Invalid,
            nestedStack.FrameInterfaceRegistry).Value;
        ParseOptions nestedSkip = new(FieldTreeMode.Skip, firstProtocol: wrapperId, observers: new[] { observer });
        bool nestedOk = Packet.TryParse(0, nestedStack, wrappedFrame, in nestedSkip, out _,
            out ParseFailure nestedFailure);

        await Assert.That(nestedOk).IsTrue();
        await Assert.That(nestedFailure).IsEqualTo(ParseFailure.None);
        await Assert.That(collector.Captured.AsSpan().SequenceEqual(plain)).IsTrue();
    }

    /// <summary>
    /// Verifies deflate, brotli, and unknown <c>Content-Encoding</c> header values through the split header scan.
    /// </summary>
    /// <param name="encodingHeader">Header value placed in <c>Content-Encoding</c>.</param>
    [Test]
    [Arguments("deflate")]
    [Arguments("br")]
    [Arguments("x-unknown")]
    public async Task ContentEncodingVariantsDecodeOrPreserveRawBody(string encodingHeader)
    {
        byte[] plain = Encoding.ASCII.GetBytes("decoded-content-encoding-check");
        byte[] wireBody = encodingHeader switch
        {
            "deflate" => _Deflate(plain),
            "br" => _Brotli(plain),
            _ => plain,
        };
        byte[] httpBytes =
        [
            .. Encoding.ASCII.GetBytes(
                Invariant($"HTTP/1.1 200 OK\r\nContent-Encoding: {encodingHeader}\r\nContent-Length: {wireBody.Length}\r\n\r\n")),
            .. wireBody,
        ];

        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(HttpHardeningTests.BuildHttpFrame(httpBytes));
        using (stack)
        {
            if (encodingHeader == "x-unknown")
            {
                await ProtocolTestHelper.AssertFieldNotPresent(stack, packet, "http.payload.decoded").ConfigureAwait(false);
                await ProtocolTestHelper.AssertBytesField(stack, packet, "http.payload", plain).ConfigureAwait(false);
            }
            else
            {
                await ProtocolTestHelper.AssertBytesField(stack, packet, "http.payload.decoded", plain).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Compresses <paramref name="plain"/> with raw DEFLATE.</summary>
    /// <param name="plain">Uncompressed input bytes.</param>
    /// <returns>Compressed DEFLATE bytes.</returns>
    private static byte[] _Deflate(byte[] plain)
    {
        using MemoryStream output = new();
        using (DeflateStream deflate = new(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            deflate.Write(plain);
        }

        return output.ToArray();
    }

    /// <summary>Compresses <paramref name="plain"/> with Brotli.</summary>
    /// <param name="plain">Uncompressed input bytes.</param>
    /// <returns>Compressed Brotli bytes.</returns>
    private static byte[] _Brotli(byte[] plain)
    {
        using MemoryStream output = new();
        using (BrotliStream brotli = new(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            brotli.Write(plain);
        }

        return output.ToArray();
    }

    /// <summary>Synthetic outer lazy protocol that calls <c>http</c> from inside a lazy populator.</summary>
    private sealed class NestedLazyHttpWrapper : IProtocol
    {
        /// <inheritdoc/>
        public string Name => "nestedwrap";

        /// <inheritdoc/>
        public string UiName => "Nested Lazy HTTP Wrapper";

        /// <summary>Lazy container field identifier registered at startup.</summary>
        internal FieldId ContainerFieldId { get; set; }

        /// <summary>Resolved HTTP protocol instance invoked from the outer populator.</summary>
        internal IProtocol HttpProtocolInstance { get; set; } = null!;

        /// <inheritdoc/>
        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            parentField.AppendLazy(ContainerFieldId, FieldValue.None, _Populate, FieldValue.NewBytes(data), null);
            return data.Length;
        }

        /// <summary>Dispatches HTTP inside the outer lazy expansion.</summary>
        /// <param name="context">Lazy expansion context.</param>
        /// <returns>Result of the nested HTTP parse.</returns>
        private ParseResult _Populate(in LazyContext context)
        {
            if (!context.Input.Data.TryGetAsBytes(out ReadOnlyMemory<byte> bytes))
            {
                return 0;
            }

            MutField container = context.Container;
            ParseContext emptyContext = ParseContext.Empty;
            return HttpProtocolInstance.Parse(in container, bytes, in emptyContext);
        }
    }

    /// <summary>Captures the bytes of a target field emitted during a tree-free parse.</summary>
    /// <param name="targetFieldId">Target bytes field identifier.</param>
    private sealed class DecodedBytesObserver(FieldId targetFieldId) : IFieldObserver
    {
        /// <summary>Captured bytes, or empty when the field was not emitted.</summary>
        internal byte[] Captured { get; private set; } = [];

        /// <inheritdoc/>
        public void BeginPacket(PacketId id, Timestamp timestamp)
        {
        }

        /// <inheritdoc/>
        public void EndPacket(PacketId id, bool complete)
        {
        }

        /// <inheritdoc/>
        public void OnField(in FieldVisit visit)
        {
            if (visit.FieldId == targetFieldId && visit.Value.Data.TryGetAsBytes(out ReadOnlyMemory<byte> bytes))
            {
                Captured = bytes.ToArray();
            }
        }
    }

    #endregion
}

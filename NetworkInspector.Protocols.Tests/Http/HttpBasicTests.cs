// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Tests;

/// <summary>
/// Tests for HTTP/1.x protocol parsing (RFC 7230–7235).
/// Verifies request line, response line, header fields, and content-type dispatch.
/// HTTP is carried over TCP port 80; the full Ethernet + IPv4 + TCP stack is exercised.
/// </summary>
internal sealed class HttpBasicTests
{
    #region Frame helpers

    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x66, 0x77, 0x88, 0x99, 0xAA, 0xBB]);

    // 10.0.0.1 and 10.0.0.2
    private static readonly IPv4Address _ClientIp = new(0x0A000001);
    private static readonly IPv4Address _ServerIp = new(0x0A000002);

    /// <summary>
    /// Builds an Ethernet + IPv4 + TCP + HTTP payload frame.
    /// The TCP destination port is 80 so the stack dispatches to HTTP.
    /// </summary>
    private static byte[] _BuildHttpFrame(string httpMessage, ushort dstPort = 80)
    {
        byte[] httpBytes = Encoding.ASCII.GetBytes(httpMessage);
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(_ClientIp, _ServerIp);
        TcpLayer tcp = new(49152, dstPort, seqNum: 1, ackNum: 0, flags: TcpFlags.Psh | TcpFlags.Ack);
        return FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues().EmitFrame(httpBytes);
    }

    private const string _HttpGetRequest =
        "GET /index.html HTTP/1.1\r\n" +
        "Host: example.com\r\n" +
        "User-Agent: TestAgent/1.0\r\n" +
        "\r\n";

    private const string _HttpPostRequest =
        "POST /api/data HTTP/1.1\r\n" +
        "Host: api.example.com\r\n" +
        "Content-Type: application/json\r\n" +
        "Content-Length: 2\r\n" +
        "\r\n" +
        "{}";

    private const string _Http200Response =
        "HTTP/1.1 200 OK\r\n" +
        "Content-Type: text/plain\r\n" +
        "Content-Length: 5\r\n" +
        "\r\n" +
        "Hello";

    private const string _Http404Response =
        "HTTP/1.1 404 Not Found\r\n" +
        "Content-Length: 0\r\n" +
        "\r\n";

    private const string _Http101Response =
        "HTTP/1.1 101 Switching Protocols\r\n" +
        "Upgrade: websocket\r\n" +
        "Connection: Upgrade\r\n" +
        "\r\n";

    private const string _HttpChunkedResponse =
        "HTTP/1.1 200 OK\r\n" +
        "Transfer-Encoding: chunked\r\n" +
        "\r\n" +
        "5\r\n" +
        "Hello\r\n" +
        "0\r\n" +
        "\r\n";

    #endregion

    #region Request parsing

    [Test]
    [Arguments(FieldTreeMode.Build, false)]
    [Arguments(FieldTreeMode.Build, true)]
    [Arguments(FieldTreeMode.Skip, false)]
    [Arguments(FieldTreeMode.Skip, true)]
    public async Task SelectiveHttpAndJsonFieldsAgreeAcrossTreeAndIndexModes(FieldTreeMode mode, bool indexed)
    {
        using Stack stack = ProtocolTestHelper.BuildStack();
        FieldId method = stack.GetFieldId("http.request.method")!.Value;
        FieldId key = stack.GetFieldId("json.key")!.Value;
        FieldId number = stack.GetFieldId("json.value.number")!.Value;
        ValueCache cache = new(stack, [new ValueCacheFieldConfig(number, ValueCaptureMode.AllOccurrences)]);
        CollectText collector = new();
        ParseObserver observer = new() { Observer = collector, Watch = FieldWatch.ForExtraction(stack, method, key) };
        PacketIndex? index = indexed ? new PacketIndex(stack) : null;
        // A JSON body may end in whitespace that looks like the HTTP end-of-headers marker.
        // Both indexed and unindexed parses must dispatch the body after the first header boundary.
        byte[] data = "POST / HTTP/1.1\r\nContent-Type: application/json\r\n\r\n{\"port\":80,\"end\":null}\r\n\r\n"u8.ToArray();
        Frame frame = Frame.Create(0, Timestamp.FromMillis(0), data, LinkType.Ethernet, FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;
        ParseOptions options = new(fieldTree: mode, cache: cache, index: index, firstProtocol: stack.GetProtocolId("http"),
            observers: new[] { observer });
        bool parsed = Packet.TryParse(0, stack, frame, in options, out Packet? packet, out ParseFailure failure);
        await Assert.That(parsed).IsTrue();
        await Assert.That(failure).IsEqualTo(ParseFailure.None);
        await Assert.That(packet!.ErrorCount).IsEqualTo(0);
        await Assert.That(collector.Values).Contains(("POST", method));
        await Assert.That(collector.Values).Contains(("port", key));
        await Assert.That(collector.Values).Contains(("end", key));
        ValueCacheSeries<string> values = cache.GetSeries<string>(number);
        await Assert.That(values.Count).IsEqualTo(1);
        await Assert.That(values.GetValue(0)).IsEqualTo("80");
        if (index is not null)
        {
            await Assert.That(index.GroupCardinality(stack.GetIndexGroupId("json.null")!.Value)).IsEqualTo(1L);
        }
    }

    /// <summary>Copies selected text values during the callback, including on a tree-free parse.</summary>
    private sealed class CollectText : IFieldObserver
    {
        internal List<(string Text, FieldId Id)> Values { get; } = [];
        public void BeginPacket(PacketId id, Timestamp timestamp) { }
        public void EndPacket(PacketId id, bool complete) { }
        public void OnField(in FieldVisit visit)
        {
            if (visit.Value.Data.TryGetAsString(out string? text))
            {
                Values.Add((text, visit.FieldId));
            }
        }
    }

    [Test]
    public async Task SkipDetailsObserverCanParseAnotherHttpMessageBeforeTheOuterCallbackRuns()
    {
        using Stack outer = ProtocolTestHelper.BuildStack();
        using Stack inner = ProtocolTestHelper.BuildStack();
        FieldId outerMethod = outer.GetFieldId("http.request.method")!.Value;
        FieldId outerHost = outer.GetFieldId("http.host")!.Value;
        FieldId innerCode = inner.GetFieldId("http.response.code")!.Value;
        FieldId innerHost = inner.GetFieldId("http.host")!.Value;
        ValueCache outerCache = new(outer, [new ValueCacheFieldConfig(outerMethod, ValueCaptureMode.AllOccurrences),
            new ValueCacheFieldConfig(outerHost, ValueCaptureMode.AllOccurrences)]);
        ValueCache innerCache = new(inner, [new ValueCacheFieldConfig(innerCode, ValueCaptureMode.AllOccurrences),
            new ValueCacheFieldConfig(innerHost, ValueCaptureMode.AllOccurrences)]);
        Frame request = Frame.Create(0, Timestamp.FromMillis(0), "GET /outer HTTP/1.1\r\nHost: outside\r\n\r\n"u8.ToArray(),
            LinkType.Ethernet, FrameInterfaceId.Invalid, outer.FrameInterfaceRegistry).Value;
        Frame response = Frame.Create(0, Timestamp.FromMillis(0), "HTTP/1.0 202 Accepted\r\nHost: inside\r\n\r\n"u8.ToArray(),
            LinkType.Ethernet, FrameInterfaceId.Invalid, inner.FrameInterfaceRegistry).Value;
        FieldId outerDetails = outer.GetFieldId("http.details")!.Value;
        bool innerParsed = false;
        Packet? innerPacket = null;
        OnDetails observer = new(outerDetails, () =>
        {
            ParseOptions nested = new(FieldTreeMode.Skip, innerCache, firstProtocol: inner.GetProtocolId("http"));
            innerParsed = Packet.TryParse(0, inner, response, in nested, out innerPacket, out _);
        });
        ParseObserver watch = new() { Observer = observer, Watch = FieldWatch.Only(outer, outerDetails) };
        ParseOptions options = new(FieldTreeMode.Skip, outerCache, firstProtocol: outer.GetProtocolId("http"),
            observers: new[] { watch });
        bool outerParsed = Packet.TryParse(0, outer, request, in options, out Packet? outerPacket, out _);

        await Assert.That(outerParsed && innerParsed).IsTrue();
        await Assert.That(observer.Calls).IsEqualTo(1);
        await Assert.That(outerPacket!.ErrorCount).IsEqualTo(0);
        await Assert.That(innerPacket!.ErrorCount).IsEqualTo(0);
        await Assert.That(outerCache.GetSeries<string>(outerMethod).GetValue(0)).IsEqualTo("GET");
        await Assert.That(outerCache.GetSeries<string>(outerHost).GetValue(0)).IsEqualTo("outside");
        await Assert.That(innerCache.GetSeries<ulong>(innerCode).GetValue(0)).IsEqualTo(202UL);
        await Assert.That(innerCache.GetSeries<string>(innerHost).GetValue(0)).IsEqualTo("inside");
    }

    /// <summary>Starts a second parse during the earliest notification of the outer details group.</summary>
    private sealed class OnDetails(FieldId details, Action reenter) : IFieldObserver
    {
        internal int Calls { get; private set; }
        public void BeginPacket(PacketId id, Timestamp timestamp) { }
        public void EndPacket(PacketId id, bool complete) { }
        public void OnField(in FieldVisit visit)
        {
            if (visit.FieldId == details)
            {
                Calls++;
                reenter();
            }
        }
    }

    [Test]
    public async Task BodyParserFailureSurvivesFieldObserversAndStillShowsHttpHeaders()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        ProtocolRegistration.RegisterStandardProtocols(builder);
        RefusingBody refusing = new();
        builder.RegisterProtocol(refusing, static (b, id, _) =>
            b.RegisterParserInStringTableByName(HttpProtocol.ContentTypeTableName, "application/example", id));
        using Stack stack = builder.Build();
        FieldId method = stack.GetFieldId("http.request.method")!.Value;
        RecordingFailure observer = new(method);
        ParseObserver selection = new() { Observer = observer, Watch = FieldWatch.ForExtraction(stack, method) };
        byte[] bytes = "POST / HTTP/1.1\r\nContent-Type: application/example\r\nContent-Length: 1\r\n\r\nx"u8.ToArray();
        Frame frame = Frame.Create(0, Timestamp.FromMillis(0), bytes, LinkType.Ethernet, FrameInterfaceId.Invalid, stack
            .FrameInterfaceRegistry).Value;
        ParseOptions options = new(firstProtocol: stack.GetProtocolId("http"), observers: new[] { selection });
        bool parsed = Packet.TryParse(0, stack, frame, in options, out Packet? packet, out _);
        await Assert.That(parsed).IsTrue();
        await Assert.That(observer.Calls).IsEqualTo(1);
        await ProtocolTestHelper.AssertStringFieldContains(stack, packet!, "packet.error", "body decoder refused").ConfigureAwait(false);
        await ProtocolTestHelper.AssertStringField(stack, packet!, "http.request.method", "POST").ConfigureAwait(false);
    }

    private sealed class RefusingBody : IProtocol
    {
        public string Name => "refusingbody";
        public string UiName => "Refusing body";
        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context) =>
            NetworkInspector.Core.Errors.ParseError.Custom(Name, "body decoder refused");
    }

    private sealed class RecordingFailure(FieldId method) : IFieldObserver
    {
        internal int Calls { get; private set; }
        public void BeginPacket(PacketId id, Timestamp timestamp) { }
        public void EndPacket(PacketId id, bool complete) { }
        public void OnField(in FieldVisit visit)
        {
            if (visit.FieldId != method)
            {
                return;
            }
            Calls++;
            // Another parse call on the callback thread can replace its transient error slot.
            _ = (ParseResult)NetworkInspector.Core.Errors.ParseError.Custom("observer", "separate observer failure");
        }
    }

    [Test]
    public async Task RepeatedHeadersKeepWireOrderAndCaseWhileDispatchUsesLastType()
    {
        using Stack stack = ProtocolTestHelper.BuildStack();
        const string message = "POST / HTTP/1.0\r\nContent-Type: text/plain\r\ncOnTeNt-TyPe: Application/Json; Charset=UTF-8\r\n"
            + "Content-Length: 2\r\ncontent-length: invalid\r\nX-Custom: AbC\r\n\r\n{}";
        Frame frame = Frame.Create(0, Timestamp.FromMillis(0), Encoding.ASCII.GetBytes(message), LinkType.Ethernet,
            FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;
        PacketIndex index = new(stack);
        ParseOptions options = new(firstProtocol: stack.GetProtocolId("http"), index: index);
        bool parsed = Packet.TryParse(0, stack, frame, in options, out Packet? packet, out _);
        await Assert.That(parsed).IsTrue();
        await Assert.That(packet!.ErrorCount).IsEqualTo(0);
        await ProtocolTestHelper.AssertFieldExists(stack, packet, "json").ConfigureAwait(false);
        await ProtocolTestHelper.AssertStringField(stack, packet, "http.content_type_value", "Application/Json; Charset=UTF-8").ConfigureAwait(false);
        await ProtocolTestHelper.AssertU64Field(stack, packet, "http.content_length", 2).ConfigureAwait(false);
        await Assert.That(index.GroupCardinality(stack.GetIndexGroupId("http.content_length")!.Value)).IsEqualTo(1L);

        FieldId headerName = stack.GetFieldId("http.header.name")!.Value;
        FieldId headerValue = stack.GetFieldId("http.header.value")!.Value;
        string[] names = ["Content-Type", "cOnTeNt-TyPe", "Content-Length", "content-length", "X-Custom"];
        string[] values = ["text/plain", "Application/Json; Charset=UTF-8", "2", "invalid", "AbC"];
        FieldLookupCookie nameCookie = default;
        FieldLookupCookie valueCookie = default;
        for (int i = 0; i < names.Length; i++)
        {
            bool foundName = packet.TryGetNextField(headerName, ref nameCookie, out Field name, materialize: true);
            bool foundValue = packet.TryGetNextField(headerValue, ref valueCookie, out Field value, materialize: true);
            await Assert.That(foundName && foundValue).IsTrue();
            name.Value.Data.TryGetAsString(out string? actualName);
            value.Value.Data.TryGetAsString(out string? actualValue);
            await Assert.That(actualName).IsEqualTo(names[i]);
            await Assert.That(actualValue).IsEqualTo(values[i]);
        }
        bool moreNames = packet.TryGetNextField(headerName, ref nameCookie, out _, materialize: true);
        bool moreValues = packet.TryGetNextField(headerValue, ref valueCookie, out _, materialize: true);
        await Assert.That(moreNames || moreValues).IsFalse();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task HttpDetailsAndDecodedBodyOpenIndependently(bool openHttp)
    {
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(_BuildHttpFrame(_HttpPostRequest));
        using (stack)
        {
            await LazyRegistrationProbe.Check(packet, typeof(HttpProtocol), LazyRegistrationProbe.State.None);
            FieldLookupCookie cookie = default;
            bool found = packet.TryGetNextField(stack.GetFieldId("http")!.Value, ref cookie, out Field http,
                materialize: false);
            await Assert.That(found).IsTrue();
            await Assert.That(http.ChildCount(materialize: false)).IsEqualTo((ushort)2);
            bool hasBody = http.TryGetFirstChild(out Field json, materialize: false);
            bool hasDetails = http.TryGetLastChild(out Field details, materialize: false);
            await Assert.That(hasBody && hasDetails).IsTrue();
            await Assert.That(json.FieldId).IsEqualTo(stack.GetFieldId("json")!.Value);
            await Assert.That(details.FieldId).IsEqualTo(stack.GetFieldId("http.details")!.Value);
            await Assert.That(json.ChildCount(materialize: false)).IsEqualTo((ushort)0);
            await Assert.That(details.ChildCount(materialize: false)).IsEqualTo((ushort)0);

            if (openHttp)
            {
                await ProtocolTestHelper.AssertStringField(stack, packet, "http.request.method", "POST").ConfigureAwait(false);
                await Assert.That(json.ChildCount(materialize: false)).IsEqualTo((ushort)0);
                await Assert.That(details.ChildCount(materialize: false)).IsGreaterThan((ushort)0);
            }
            else
            {
                await Assert.That(json.ChildCount(materialize: true)).IsGreaterThan((ushort)0);
                await Assert.That(details.ChildCount(materialize: false)).IsEqualTo((ushort)0);
            }
        }
    }

    [Test]
    public async Task OpeningTheDeferredHttpAndJsonSiblingsFillsBothGroups()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        ProtocolRegistration.RegisterStandardProtocols(builder);
        LazyTransport transport = new();
        ProtocolId outer = builder.RegisterProtocol(transport, (b, id, _) =>
            transport.Group = b.RegisterField(id, "lazytransport.group", "Payload", FieldType.None));
        using Stack stack = builder.Build();
        Frame frame = Frame.Create(0, Timestamp.FromMillis(0), Encoding.ASCII.GetBytes(_HttpPostRequest), LinkType
            .Ethernet, FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;
        ParseOptions options = new(firstProtocol: outer);
        bool parsed = Packet.TryParse(0, stack, frame, in options, out Packet? packet, out _);
        await Assert.That(parsed).IsTrue();
        await Assert.That(packet!.ErrorCount).IsEqualTo(0);
        foreach (string name in new[] { "http.details", "json" })
        {
            FieldLookupCookie cookie = default;
            bool found = packet.TryGetNextField(stack.GetFieldId(name)!.Value, ref cookie, out Field group,
                materialize: false);
            await Assert.That(found).IsTrue();
            await Assert.That(group.ChildCount(materialize: true)).IsGreaterThan((ushort)0);
        }
    }

    private sealed class LazyTransport : IProtocol
    {
        public string Name => "lazytransport";
        public string UiName => "Lazy transport";
        internal FieldId Group { get; set; }

        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            ProtocolId http = context.Stack!.GetProtocolId("http")!.Value;
            MutField outer = parentField.AppendLazy(Group, FieldValue.None, static (in LazyContext _) => 0);
            // Opening this ancestor leaves later nested containers available for independent reads.
            // Dispatch on the ingest stack while packet metadata may still be updated.
            outer.MaterializeIfLazy();
            return outer.CallProtocol(http, data, in context);
        }
    }

    [Test]
    [Arguments(FieldTreeMode.Build, 3, false)]
    [Arguments(FieldTreeMode.Skip, 3, false)]
    [Arguments(FieldTreeMode.Build, 4, true)]
    [Arguments(FieldTreeMode.Skip, 4, true)]
    public async Task HttpDetailsCountAgainstTheActivePopulatorDepth(FieldTreeMode mode, int outerLevels, bool cut)
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        ProtocolRegistration.RegisterStandardProtocols(builder);
        NestedHttpTransport transport = new(outerLevels);
        ProtocolId outer = builder.RegisterProtocol(transport, (b, id, _) =>
            transport.Group = b.RegisterField(id, "nestedhttp.group", "Payload", FieldType.None));
        using Stack stack = builder.Build();
        Setting limit = settings.GetSetting("packet.maxLazyDepth")!;
        limit.SetPendingValue(SettingValue.Limit(LimitValue.Of(4)));
        limit.Apply();
        FieldId method = stack.GetFieldId("http.request.method")!.Value;
        FieldId error = stack.GetFieldId("packet.error")!.Value;
        ValueCache cache = new(stack, [new ValueCacheFieldConfig(method, ValueCaptureMode.AllOccurrences),
            new ValueCacheFieldConfig(error, ValueCaptureMode.AllOccurrences)]);
        Frame frame = Frame.Create(0, Timestamp.FromMillis(0), Encoding.ASCII.GetBytes(_HttpGetRequest), LinkType
            .Ethernet, FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;
        ParseOptions options = new(mode, cache, firstProtocol: outer);
        bool parsed = Packet.TryParse(0, stack, frame, in options, out Packet? packet, out _);

        await Assert.That(parsed).IsTrue();
        await Assert.That(packet!.ErrorCount).IsEqualTo(cut ? 1 : 0);
        await Assert.That(cache.GetSeries<string>(method).Count).IsEqualTo(cut ? 0 : 1);
        if (cut)
        {
            await Assert.That(cache.GetSeries<string>(error)[0].Value).Contains("packet.maxLazyDepth");
        }
    }

    /// <summary>Invokes a cached HTTP parser while each outer populator is still on the ingest thread's call
    /// stack.</summary>
    private sealed class NestedHttpTransport(int levels) : IProtocol
    {
        public string Name => "nestedhttp";
        public string UiName => "Nested HTTP";
        internal FieldId Group { get; set; }

        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            Stack stack = context.Stack!;
            ParseDelegate http = stack.ResolveParseDelegate(stack.GetProtocolId("http")!.Value)!;
            return _Nest(in parentField, levels, data, http);
        }

        private ParseResult _Nest(in MutField parent, int remaining, ReadOnlyMemory<byte> data, ParseDelegate http)
        {
            if (remaining == 0)
            {
                // The header-only message needs neither an index nor a content-type dispatch context.
                return http(in parent, data, ParseContext.Empty);
            }
            MutField child = parent.AppendLazy(Group, FieldValue.None,
                (in LazyContext groupContext) => _Nest(groupContext.Container, remaining - 1, data, http));
            if (remaining == levels && child.HasFieldTree)
            {
                child.MaterializeIfLazy();
            }
            return data.Length;
        }
    }

    [Test]
    public async Task HeaderOnlyHttpUsesTheSameDetailsParent()
    {
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(_BuildHttpFrame(_HttpGetRequest));
        using (stack)
        {
            FieldLookupCookie cookie = default;
            bool found = packet.TryGetNextField(stack.GetFieldId("http")!.Value, ref cookie, out Field http,
                materialize: false);
            await Assert.That(found).IsTrue();
            await Assert.That(http.ChildCount(materialize: false)).IsEqualTo((ushort)1);
            bool hasDetails = http.TryGetFirstChild(out Field details, materialize: false);
            await Assert.That(hasDetails).IsTrue();
            await Assert.That(details.FieldId).IsEqualTo(stack.GetFieldId("http.details")!.Value);
            await Assert.That(details.ChildCount(materialize: false)).IsEqualTo((ushort)0);
            await ProtocolTestHelper.AssertStringField(stack, packet, "http.host", "example.com").ConfigureAwait(false);
            await Assert.That(details.ChildCount(materialize: false)).IsGreaterThan((ushort)0);
        }
    }

    [Test]
    public async Task Parse_Http_Request_IsPresent()
    {
        byte[] frame = _BuildHttpFrame(_HttpGetRequest);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertFieldExists(stack, packet, "http.request").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_Http_Request_Method_GET()
    {
        byte[] frame = _BuildHttpFrame(_HttpGetRequest);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertStringField(stack, packet, "http.request.method", "GET").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_Http_Request_Uri()
    {
        byte[] frame = _BuildHttpFrame(_HttpGetRequest);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertStringField(stack, packet, "http.request.uri", "/index.html").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_Http_Request_Version()
    {
        byte[] frame = _BuildHttpFrame(_HttpGetRequest);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertStringField(stack, packet, "http.request.version", "HTTP/1.1").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_Http_Request_Host_Header()
    {
        byte[] frame = _BuildHttpFrame(_HttpGetRequest);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertStringField(stack, packet, "http.host", "example.com").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_Http_Request_UserAgent_Header()
    {
        byte[] frame = _BuildHttpFrame(_HttpGetRequest);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertStringField(stack, packet, "http.user_agent", "TestAgent/1.0").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_Http_Post_Method()
    {
        byte[] frame = _BuildHttpFrame(_HttpPostRequest);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertStringField(stack, packet, "http.request.method", "POST").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_Http_Post_ContentType_Header()
    {
        byte[] frame = _BuildHttpFrame(_HttpPostRequest);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertStringField(stack, packet, "http.content_type_value", "application/json").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_Http_Post_ContentLength_Header()
    {
        byte[] frame = _BuildHttpFrame(_HttpPostRequest);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertU64Field(stack, packet, "http.content_length", 2).ConfigureAwait(false);
        }
    }

    #endregion

    #region Response parsing

    [Test]
    public async Task Parse_Http_Response_IsPresent()
    {
        byte[] frame = _BuildHttpFrame(_Http200Response);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertFieldExists(stack, packet, "http.response").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_Http_Response_StatusCode_200()
    {
        byte[] frame = _BuildHttpFrame(_Http200Response);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertU64Field(stack, packet, "http.response.code", 200).ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_Http_Response_ReasonPhrase_OK()
    {
        byte[] frame = _BuildHttpFrame(_Http200Response);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertStringField(stack, packet, "http.response.phrase", "OK").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_Http_Response_StatusCode_404()
    {
        byte[] frame = _BuildHttpFrame(_Http404Response);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertU64Field(stack, packet, "http.response.code", 404).ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_Http_Response_ReasonPhrase_NotFound()
    {
        byte[] frame = _BuildHttpFrame(_Http404Response);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertStringField(stack, packet, "http.response.phrase", "Not Found").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_Http_Response_Version()
    {
        byte[] frame = _BuildHttpFrame(_Http200Response);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertStringField(stack, packet, "http.response.version", "HTTP/1.1").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_Http_Response_ContentLength()
    {
        byte[] frame = _BuildHttpFrame(_Http200Response);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertU64Field(stack, packet, "http.content_length", 5).ConfigureAwait(false);
        }
    }

    #endregion

    #region Upgrade dispatch

    [Test]
    public async Task Parse_Http_101_UpgradeFieldPresent()
    {
        byte[] frame = _BuildHttpFrame(_Http101Response);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertFieldExists(stack, packet, "http.upgrade").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_Http_101_UpgradeValue_Websocket()
    {
        byte[] frame = _BuildHttpFrame(_Http101Response);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertStringField(stack, packet, "http.upgrade", "websocket").ConfigureAwait(false);
        }
    }

    #endregion

    #region Transfer-Encoding: chunked

    [Test]
    public async Task Parse_Http_Response_ChunkedEncoding_FieldPresent()
    {
        byte[] frame = _BuildHttpFrame(_HttpChunkedResponse);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            await ProtocolTestHelper.AssertStringField(stack, packet, "http.transfer_encoding", "chunked").ConfigureAwait(false);
        }
    }

    #endregion

    #region Alternate port 8080

    [Test]
    public async Task Parse_Http_OnPort8080_RequestPresent()
    {
        byte[] frame = _BuildHttpFrame(_HttpGetRequest, dstPort: 8080);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            // HTTP protocol must be detected on port 8080 as well
            await ProtocolTestHelper.AssertFieldExists(stack, packet, "http.request.method").ConfigureAwait(false);
        }
    }

    #endregion

    #region Malformed — non-HTTP payload on port 80

    [Test]
    public async Task Parse_Http_NonHttpPayload_NotParsedAsHttp()
    {
        // Random binary data on TCP port 80 — HTTP parser returns 0 (no match)
        byte[] httpBytes = [0xFF, 0xFE, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05];
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(_ClientIp, _ServerIp);
        TcpLayer tcp = new(49152, 80, seqNum: 1, ackNum: 0, flags: TcpFlags.Psh | TcpFlags.Ack);

        byte[] frame = FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues().EmitFrame(httpBytes);

        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame);
        using (stack)
        {
            // HTTP fields must NOT be present when the payload is not an HTTP message
            await ProtocolTestHelper.AssertFieldNotPresent(stack, packet, "http.request").ConfigureAwait(false);
            await ProtocolTestHelper.AssertFieldNotPresent(stack, packet, "http.response").ConfigureAwait(false);
        }
    }

    #endregion
}

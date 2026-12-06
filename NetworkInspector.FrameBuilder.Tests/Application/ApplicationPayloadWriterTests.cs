// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Application;

/// <summary>Guards shared by every <see cref="IBufferWriter{T}"/> twin of the application payload builders.</summary>
internal sealed class ApplicationPayloadWriterTests
{
    /// <summary>One call per writer method, each with valid arguments, so only the null writer can fail it.</summary>
    /// <returns>The method name and a call that passes the given writer.</returns>
    public static IEnumerable<Func<(string Name, Action<IBufferWriter<byte>> Write)>> WriterCalls()
    {
        yield return static () => ("TlsRecordLayer.WriteRecord", static w => TlsRecordLayer.WriteRecord(w, 22, TlsRecordLayer.Tls12, []));
        yield return static () => ("TlsRecordLayer.WriteHandshakeMessage", static w => TlsRecordLayer.WriteHandshakeMessage(w, 1, []));
        yield return static () => ("TlsRecordLayer.WriteClientHelloBody",
            static w => TlsRecordLayer.WriteClientHelloBody(w, TlsRecordLayer.Tls12, new byte[32], [], [0x1301], [0],
                []));
        yield return static () => ("TlsRecordLayer.WriteServerHelloBody",
            static w => TlsRecordLayer.WriteServerHelloBody(w, TlsRecordLayer.Tls12, new byte[32], [], 0x1301, 0, []));
        yield return static () => ("TlsRecordLayer.WriteExtension", static w => TlsRecordLayer.WriteExtension(w, 0, []));
        yield return static () => ("TlsRecordLayer.WriteSniExtension", static w => TlsRecordLayer.WriteSniExtension(w, "a"));
        yield return static () => ("TlsRecordLayer.WriteAlpnExtension", static w => TlsRecordLayer.WriteAlpnExtension(w, "h2"));
        yield return static () => ("TlsRecordLayer.WriteSupportedVersionsExtension",
            static w => TlsRecordLayer.WriteSupportedVersionsExtension(w, TlsRecordLayer.Tls13));
        yield return static () => ("DtlsRecordLayer.WriteRecord", static w => DtlsRecordLayer.WriteRecord(w, 22, DtlsRecordLayer.Dtls12, 0, 0,
            []));
        yield return static () => ("DtlsRecordLayer.WriteHandshakeMessage", static w => DtlsRecordLayer.WriteHandshakeMessage(w, 1, 0, []));
        yield return static () => ("DnsLayer.WriteQuery", static w => DnsLayer.WriteQuery(w, 1, "a", 1));
        yield return static () => ("DnsLayer.WriteResponseSingleRR", static w => DnsLayer.WriteResponseSingleRR(w, 1, "a", 1, [], 0));
        yield return static () => ("DnsLayer.WriteName", static w => DnsLayer.WriteName(w, "a"));
        yield return static () => ("DnsLayer.WriteNamePointer", static w => DnsLayer.WriteNamePointer(w, 12));
        yield return static () => ("DnsLayer.WriteMxRdata", static w => DnsLayer.WriteMxRdata(w, 1, "a"));
        yield return static () => ("DnsLayer.WriteSrvRdata", static w => DnsLayer.WriteSrvRdata(w, 1, 2, 3, "a"));
        yield return static () => ("DnsLayer.WriteTxtRdata", static w => DnsLayer.WriteTxtRdata(w, "a"));
        yield return static () => ("DhcpV4Layer.WriteMessage", static w => DhcpV4Layer.WriteMessage(w, 1, 0, []));
        yield return static () => ("DhcpV6Layer.WriteMessage", static w => DhcpV6Layer.WriteMessage(w, 1, 0, []));
        yield return static () => ("Http2Layer.WriteFrame", static w => Http2Layer.WriteFrame(w, 0, 0, 1, []));
        yield return static () => ("Http2Layer.WriteSettingsBody", static w => Http2Layer.WriteSettingsBody(w, ((ushort)3, 100u)));
        yield return static () => ("Http2Layer.WritePingBody", static w => Http2Layer.WritePingBody(w, 1));
        yield return static () => ("Http2Layer.WriteWindowUpdateBody", static w => Http2Layer.WriteWindowUpdateBody(w, 1));
        yield return static () => ("Http2Layer.WriteRstStreamBody", static w => Http2Layer.WriteRstStreamBody(w, 1));
        yield return static () => ("Http2Layer.WriteGoawayBody", static w => Http2Layer.WriteGoawayBody(w, 1, 0));
        yield return static () => ("Http2Layer.WriteHpackIndexed", static w => Http2Layer.WriteHpackIndexed(w, 2));
    }

    /// <summary>Every writer twin rejects a null writer with the parameter named, and writes into a real one.</summary>
    /// <param name="name">The writer method under test, for the test name.</param>
    /// <param name="write">A valid call of that method with the given writer.</param>
    [Test]
    [MethodDataSource(nameof(WriterCalls))]
    public async Task WriterTwinRejectsNullWriterAndWritesIntoARealOne(string name, Action<IBufferWriter<byte>> write)
    {
        ArrayBufferWriter<byte> writer = new();

        ArgumentNullException? error = await Assert.That(() => write(null!)).Throws<ArgumentNullException>();
        write(writer);

        await Assert.That(name).IsNotEmpty();
        await Assert.That(error?.ParamName).IsEqualTo("writer");
        await Assert.That(writer.WrittenCount).IsGreaterThan(0);
    }
}

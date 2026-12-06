// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests;

/// <summary>
/// Shared frame emission, frame collection, and reference checksum helpers for the FrameBuilder tests, so every test
/// class drives a <see cref="FB.FrameSequence{TStack,TTrailer,TInterceptor}"/> and checks a checksum the same way.
/// </summary>
/// <remarks>
/// The emission helpers are synchronous on purpose: a <see cref="FB.FrameSequence{TStack,TTrailer,TInterceptor}"/>
/// is a <see langword="ref struct"/> and cannot live across an <see langword="await"/> (CS4007), so an
/// <see langword="async"/> test calls these helpers and awaits its assertions afterwards.
/// The reference checksums are written out bit by bit and never call the library, so a wrong library checksum
/// cannot hide behind the same code path.
/// Thread safety: stateless; every member is safe for concurrent use.
/// </remarks>
internal static class FrameTestHelpers
{
    #region Frame emission

    /// <summary>Builds <paramref name="created"/> once and writes its first frame into
    /// <paramref name="dst"/>.</summary>
    /// <typeparam name="TStack">Stateless cons-list of the stack.</typeparam>
    /// <typeparam name="TTrailer">Trailer layer of the stack.</typeparam>
    /// <typeparam name="TInterceptor">Frame interceptor of the stack.</typeparam>
    /// <param name="created">Stack to build.</param>
    /// <param name="payload">Payload appended after the innermost layer; empty for none.</param>
    /// <param name="dst">Frame buffer; must hold the whole frame.</param>
    /// <returns>
    /// Whether <c>MoveNext</c> wrote a frame, the written byte count (0 when nothing was written), and the build status
    /// after the first <c>MoveNext</c>.
    /// </returns>
    internal static (bool Emitted, int Length, FB.BuildStatus Status) EmitOnce<TStack, TTrailer, TInterceptor>(
        in FB.CreatedStack<TStack, TTrailer, TInterceptor> created,
        ReadOnlySpan<byte> payload,
        Span<byte> dst)
        where TStack : struct, FB.IStackNode, FB.IStatelessStack
        where TTrailer : struct, FB.ITrailerLayer
        where TInterceptor : struct, FB.IFrameInterceptor
    {
        using FB.FrameSequence<TStack, TTrailer, TInterceptor> seq = created.Build(payload);
        bool emitted = seq.MoveNext(dst, out int written);
        return (emitted, written, seq.Status);
    }

    /// <summary>
    /// Builds <paramref name="created"/> once, writes its first frame into <paramref name="dst"/>, and returns only the
    /// written byte count, for tests that check the frame bytes and not the status.
    /// </summary>
    /// <typeparam name="TStack">Stateless cons-list of the stack.</typeparam>
    /// <typeparam name="TTrailer">Trailer layer of the stack.</typeparam>
    /// <typeparam name="TInterceptor">Frame interceptor of the stack.</typeparam>
    /// <param name="created">Stack to build.</param>
    /// <param name="payload">Payload appended after the innermost layer; empty for none.</param>
    /// <param name="dst">Frame buffer; must hold the whole frame.</param>
    /// <returns>The written byte count; 0 when the first <c>MoveNext</c> wrote nothing.</returns>
    internal static int EmitOnceLength<TStack, TTrailer, TInterceptor>(
        in FB.CreatedStack<TStack, TTrailer, TInterceptor> created,
        ReadOnlySpan<byte> payload,
        Span<byte> dst)
        where TStack : struct, FB.IStackNode, FB.IStatelessStack
        where TTrailer : struct, FB.ITrailerLayer
        where TInterceptor : struct, FB.IFrameInterceptor
        => EmitOnce(in created, payload, dst).Length;

    #endregion

    #region Frame collection

    /// <summary>
    /// Builds <paramref name="created"/> once and copies every frame the sequence writes, in emission order, for
    /// fragmenting and segmenting stacks.
    /// </summary>
    /// <typeparam name="TStack">Stateless cons-list of the stack.</typeparam>
    /// <typeparam name="TTrailer">Trailer layer of the stack.</typeparam>
    /// <typeparam name="TInterceptor">Frame interceptor of the stack.</typeparam>
    /// <param name="created">Stack to build.</param>
    /// <param name="payload">Payload appended after the innermost layer; empty for none.</param>
    /// <param name="frameBufferBytes">Size of the scratch buffer each frame is written into; must hold the largest
    /// frame.</param>
    /// <returns>One exact-length copy per frame; empty when the first <c>MoveNext</c> wrote nothing.</returns>
    /// <remarks>Cost: one scratch array plus one array per frame; test code only.</remarks>
    internal static List<byte[]> CollectFrames<TStack, TTrailer, TInterceptor>(
        in FB.CreatedStack<TStack, TTrailer, TInterceptor> created,
        ReadOnlySpan<byte> payload,
        int frameBufferBytes)
        where TStack : struct, FB.IStackNode, FB.IStatelessStack
        where TTrailer : struct, FB.ITrailerLayer
        where TInterceptor : struct, FB.IFrameInterceptor
    {
        using FB.FrameSequence<TStack, TTrailer, TInterceptor> seq = created.Build(payload);
        List<byte[]> result = [];
        byte[] scratch = new byte[frameBufferBytes];
        while (seq.MoveNext(scratch, out int written))
        {
            byte[] frame = new byte[written];
            scratch.AsSpan(0, written).CopyTo(frame);
            result.Add(frame);
        }

        return result;
    }

    /// <summary>
    /// Emits the next logical packet of <paramref name="session"/> and copies every frame it writes, in emission order,
    /// for stateful stacks that fragment or segment one packet into several frames.
    /// </summary>
    /// <typeparam name="TStack">Cons-list of the stateful stack.</typeparam>
    /// <param name="session">Open session; advances its per-packet state once.</param>
    /// <param name="payload">Payload appended after the innermost layer; empty for none.</param>
    /// <param name="frameBufferBytes">Size of the scratch buffer each frame is written into; must hold the largest
    /// frame.</param>
    /// <returns>One exact-length copy per frame, and the build status after the last <c>MoveNext</c>.</returns>
    /// <remarks>Cost: one scratch array plus one array per frame; test code only.</remarks>
    internal static (List<byte[]> Frames, FB.BuildStatus Status) CollectPacketFrames<TStack>(
        FB.Session<TStack, FB.NoTrailer, FB.NoInterceptor> session,
        ReadOnlySpan<byte> payload,
        int frameBufferBytes)
        where TStack : struct, FB.IStackNode
    {
        using FB.StatefulFrameSequence<TStack, FB.NoTrailer, FB.NoInterceptor> seq = session.NextPacket(payload);
        List<byte[]> result = [];
        byte[] scratch = new byte[frameBufferBytes];
        while (seq.MoveNext(scratch, out int written))
        {
            result.Add(scratch.AsSpan(0, written).ToArray());
        }

        return (result, seq.Status);
    }

    #endregion

    #region Reference checksums

    /// <summary>
    /// Computes the IEEE 802.3 CRC-32 (reflected polynomial 0xEDB88320, initial value and final XOR 0xFFFFFFFF) of
    /// <paramref name="data"/> bit by bit, to verify a frame check sequence independently of the library.
    /// </summary>
    /// <param name="data">Bytes the CRC covers; empty gives 0.</param>
    /// <returns>The CRC-32 value as the arithmetic number; Ethernet stores it least significant byte first.</returns>
    internal static uint ComputeReferenceCrc32(ReadOnlySpan<byte> data)
    {
        const uint Polynomial = 0xEDB88320u;
        uint crc = 0xFFFFFFFFu;
        for (int i = 0; i < data.Length; i++)
        {
            crc ^= data[i];
            for (int k = 0; k < 8; k++)
            {
                if ((crc & 1) != 0)
                {
                    crc = Polynomial ^ (crc >> 1);
                }
                else
                {
                    crc = crc >> 1;
                }
            }
        }

        return ~crc;
    }

    /// <summary>
    /// Sums the IPv6 pseudo-header (RFC 8200 §8.1) and the upper-layer message of an IPv6 frame in one's complement
    /// arithmetic and returns the complement, word by word and independently of the library.
    /// </summary>
    /// <param name="frame">Frame that holds a fixed 40-byte IPv6 header at <paramref name="ipv6Offset"/>.</param>
    /// <param name="ipv6Offset">Offset of the IPv6 header in <paramref name="frame"/>.</param>
    /// <param name="nextHeader">Upper-layer protocol number of the pseudo-header.</param>
    /// <param name="messageOffset">Offset of the upper-layer message; the message runs to the end of
    /// <paramref name="frame"/>.</param>
    /// <returns>
    /// 0 when the message carries a valid checksum over the pseudo-header; any other value when it does not.
    /// </returns>
    internal static ushort VerifyIPv6UpperLayerChecksum(ReadOnlySpan<byte> frame, int ipv6Offset, byte nextHeader,
        int messageOffset)
    {
        // Pseudo-header: source and destination address, 32-bit upper-layer length, three zero bytes, next header.
        ulong sum = 0;
        ReadOnlySpan<byte> addresses = frame.Slice(ipv6Offset + 8, 32);
        for (int i = 0; i < addresses.Length; i += 2)
        {
            sum += BinaryPrimitives.ReadUInt16BigEndian(addresses.Slice(i, 2));
        }

        ReadOnlySpan<byte> message = frame[messageOffset..];
        uint upperLayerLength = (uint)message.Length;
        sum += upperLayerLength >> 16;
        sum += upperLayerLength & 0xFFFFu;
        sum += nextHeader;

        // Message words; an odd last byte is padded with a zero byte on the right.
        for (int i = 0; i + 1 < message.Length; i += 2)
        {
            sum += BinaryPrimitives.ReadUInt16BigEndian(message.Slice(i, 2));
        }

        if ((message.Length & 1) != 0)
        {
            sum += (ulong)message[^1] << 8;
        }

        while ((sum >> 16) != 0)
        {
            sum = (sum & 0xFFFFu) + (sum >> 16);
        }

        return (ushort)(~sum & 0xFFFFu);
    }

    #endregion
}

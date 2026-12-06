// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values.Tests;

/// <summary>
/// Proves that formatting and parsing into caller buffers allocate nothing, on the success path and on every failure
/// path:
/// a refused text, a buffer that is too short, and too few bytes.
/// </summary>
/// <remarks>
/// Runs alone (<see cref="NotInParallelAttribute"/>): the allocation counter is per thread, but TUnit may schedule
/// other
/// tests on the same worker thread between the two counter reads, which would attribute their allocations to this test.
/// </remarks>
[NotInParallel(nameof(AllocationTests))]
internal sealed class AllocationTests
{
    #region Fields

    private static readonly MacAddress _Mac = new(0xABCDEF012345UL);
    private static readonly Eui64 _Eui = new(0xABCDEF0123456789UL);
    private static readonly IPv4Address _Ipv4 = new(0xC0A8010Au);
    private static readonly IPv6Address _Ipv6 = new(0xFE80ABCD_00000000UL, 0x0000_00EF_0000_0001UL);
    private static readonly Uuid _Uuid = new(0xABCDEF0123456789UL, 0xFEDCBA9876543210UL);
    private static readonly Timestamp _Time = new(-1_700_000_000_123_456_789L);

    #endregion

    #region Tests

    [Test, Property("Card", "TEST-VALUES-COST")]
    public async Task FormattingAndParsingAllocateNothingOnSuccessAndFailurePaths()
    {
        (long smallestRound, bool allHeld) = _MeasureSmallestRound(warmup: 100, rounds: 5, perRound: 1_000);

        await Assert.That(allHeld).IsTrue();
        await Assert.That(smallestRound).IsEqualTo(0L);
    }

    #endregion

    #region Helpers

    /// <summary>
    /// Runs every path once per iteration and measures the bytes this thread allocates per round. Synchronous on
    /// purpose:
    /// no await may move the work to another thread between the two counter reads.
    /// </summary>
    /// <param name="warmup">Iterations before the first measured round, so the JIT and static setup do not
    /// count.</param>
    /// <param name="rounds">Measured rounds; the smallest counts (a real per-call allocation shows in every
    /// round).</param>
    /// <param name="perRound">Iterations per round.</param>
    /// <returns>The smallest allocated byte count of a round, and whether every call returned its expected
    /// result.</returns>
    private static (long SmallestRound, bool AllHeld) _MeasureSmallestRound(int warmup, int rounds, int perRound)
    {
        bool allHeld = _RunAllPaths(warmup);
        long smallest = long.MaxValue;

        for (int round = 0; round < rounds; round++)
        {
            long start = GC.GetAllocatedBytesForCurrentThread();
            allHeld &= _RunAllPaths(perRound);
            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - start);
        }

        return (smallest, allHeld);
    }

    /// <summary>Runs the success and the failure paths of the six types <paramref name="count"/> times.</summary>
    /// <param name="count">The iteration count.</param>
    /// <returns><see langword="true"/> when every call gave its expected result in every iteration.</returns>
    private static bool _RunAllPaths(int count)
    {
        Span<char> chars = stackalloc char[64];
        Span<char> tooShort = stackalloc char[2];
        Span<byte> utf8 = stackalloc byte[64];
        Span<byte> bytes = stackalloc byte[16];
        bool held = true;

        for (int i = 0; i < count; i++)
        {
            // MAC address
            held &= _Mac.TryFormat(chars, out int written, default, null)
                && MacAddress.TryParse(chars[..written], out MacAddress mac) && mac == _Mac;
            held &= _Mac.TryFormat(utf8, out _, "x", null);
            held &= !_Mac.TryFormat(tooShort, out _, default, null);
            held &= !MacAddress.TryParse("not a value", out _);
            held &= !MacAddress.TryFromBytes(bytes[..5], out _);

            // EUI-64
            held &= _Eui.TryFormat(chars, out written, default, null)
                && Eui64.TryParse(chars[..written], out Eui64 eui) && eui == _Eui;
            held &= _Eui.TryFormat(utf8, out _, default, null);
            held &= !_Eui.TryFormat(tooShort, out _, default, null);
            held &= !Eui64.TryParse("not a value", out _);
            held &= !Eui64.TryFromBytes(bytes[..7], out _);

            // IPv4
            held &= _Ipv4.TryFormat(chars, out written, default, null)
                && IPv4Address.TryParse(chars[..written], out IPv4Address ipv4) && ipv4 == _Ipv4;
            held &= _Ipv4.TryFormat(utf8, out _, default, null);
            held &= !_Ipv4.TryFormat(tooShort, out _, default, null);
            held &= !IPv4Address.TryParse("not a value", out _);
            held &= !IPv4Address.TryFromBytes(bytes[..3], out _);

            // IPv6
            held &= _Ipv6.TryFormat(chars, out written, default, null)
                && IPv6Address.TryParse(chars[..written], out IPv6Address ipv6) && ipv6 == _Ipv6;
            held &= _Ipv6.TryFormat(utf8, out _, "x", null);
            held &= !_Ipv6.TryFormat(tooShort, out _, default, null);
            held &= !IPv6Address.TryParse("not a value", out _);
            held &= !IPv6Address.TryFromBytes(bytes[..15], out _);

            // UUID
            held &= _Uuid.TryFormat(chars, out written, default, null)
                && Uuid.TryParse(chars[..written], out Uuid uuid) && uuid == _Uuid;
            held &= _Uuid.TryFormat(utf8, out _, default, null);
            held &= !_Uuid.TryFormat(tooShort, out _, default, null);
            held &= !Uuid.TryParse("not a value", out _);
            held &= !Uuid.TryFromBytes(bytes[..15], out _);

            // Timestamp
            held &= _Time.TryFormat(chars, out written, default, null)
                && Timestamp.TryParse(chars[..written], out Timestamp time) && time == _Time;
            held &= _Time.TryFormat(utf8, out _, default, null);
            held &= !_Time.TryFormat(tooShort, out _, default, null);
            held &= !Timestamp.TryParse("not a value", out _);
            held &= !Timestamp.TryFromBytes(bytes[..7], out _);
        }

        return held;
    }

    #endregion
}

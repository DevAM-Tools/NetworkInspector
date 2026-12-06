// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Cached;

/// <summary>
/// Hardware-accelerated Castagnoli CRC32C checksum (RFC 3720, polynomial <c>0x1EDC6F41</c>, reflected
/// <c>0x82F63B78</c>)
/// with a portable 256-entry scalar fallback. Stateless and thread-safe; allocates zero bytes.
/// </summary>
/// <remarks>
/// Uses BCL <see cref="System.Runtime.Intrinsics"/> (<see cref="Sse42.X64"/>, <see cref="Sse42"/>,
/// <see cref="Crc32.Arm64"/>, <see cref="Crc32"/>) so <c>NetworkInspector.Sources</c> adds zero extra NuGet packages.
/// Both the active hardware path and <see cref="ComputeScalar"/> are verified to produce identical digests in tests.
/// </remarks>
/// <seealso cref="SpillBlockFormat"/>
internal static class Crc32C
{
    #region Lookup table

    /// <summary>Reflected Castagnoli CRC32C polynomial (RFC 3720 format fact).</summary>
    private const uint _Polynomial = 0x82F63B78u;

    /// <summary>Precomputed 256-entry scalar Castagnoli table (1 KiB, initialized once).</summary>
    private static readonly uint[] _Table = _BuildTable();

    /// <summary>Builds the reflected Castagnoli 256-entry lookup table.</summary>
    /// <returns>The initialized 256-element table.</returns>
    private static uint[] _BuildTable()
    {
        uint[] table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint crc = i;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1u) != 0u
                    ? (crc >> 1) ^ _Polynomial
                    : crc >> 1;
            }

            table[i] = crc;
        }

        return table;
    }

    #endregion

    #region Checksum computation

    /// <summary>Computes the CRC32C digest of <paramref name="data"/> using the widest supported hardware
    /// instruction.</summary>
    /// <param name="data">Bytes to checksum.</param>
    /// <returns>The 32-bit CRC32C digest.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Compute(ReadOnlySpan<byte> data)
    {
        // Perf: dispatch widest hardware CRC32C instruction first (8 bytes/cycle on x64 SSE4.2 and ARM64) before
        // falling back to 32-bit intrinsics or the 256-entry scalar table. Keeps verification cost below ~1 us per 64
        // KiB block.
        if (Sse42.X64.IsSupported)
        {
            return _ComputeSse42X64(data);
        }

        if (Sse42.IsSupported)
        {
            return _ComputeSse42X86(data);
        }

        if (Crc32.Arm64.IsSupported)
        {
            return _ComputeArm64(data);
        }

        if (Crc32.IsSupported)
        {
            return _ComputeArm32(data);
        }

        return ComputeScalar(data);
    }

    /// <summary>Computes the CRC32C digest of <paramref name="data"/> with the portable scalar lookup table.</summary>
    /// <param name="data">Bytes to checksum.</param>
    /// <returns>The 32-bit CRC32C digest, identical to <see cref="Compute"/> on every architecture.</returns>
    internal static uint ComputeScalar(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFF_FFFFu;
        uint[] table = _Table;
        for (int i = 0; i < data.Length; i++)
        {
            crc = table[(crc ^ data[i]) & 0xFFu] ^ (crc >> 8);
        }

        return ~crc;
    }

    /// <summary>Computes CRC32C using x64 SSE4.2 64-bit instructions (8 bytes per step).</summary>
    /// <param name="data">Bytes to checksum.</param>
    /// <returns>The 32-bit CRC32C digest.</returns>
    private static uint _ComputeSse42X64(ReadOnlySpan<byte> data)
    {
        ulong crc = 0xFFFF_FFFFul;
        int offset = 0;
        int end64 = data.Length - sizeof(ulong);
        while (offset <= end64)
        {
            crc = Sse42.X64.Crc32(crc, BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(offset, sizeof(ulong))));
            offset += sizeof(ulong);
        }

        uint crc32 = (uint)crc;
        int end32 = data.Length - sizeof(uint);
        if (offset <= end32)
        {
            crc32 = Sse42.Crc32(crc32, BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, sizeof(uint))));
            offset += sizeof(uint);
        }

        while (offset < data.Length)
        {
            crc32 = Sse42.Crc32(crc32, data[offset]);
            offset++;
        }

        return ~crc32;
    }

    /// <summary>Computes CRC32C using 32-bit x86 SSE4.2 instructions (4 bytes per step).</summary>
    /// <param name="data">Bytes to checksum.</param>
    /// <returns>The 32-bit CRC32C digest.</returns>
    private static uint _ComputeSse42X86(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFF_FFFFu;
        int offset = 0;
        int end32 = data.Length - sizeof(uint);
        while (offset <= end32)
        {
            crc = Sse42.Crc32(crc, BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, sizeof(uint))));
            offset += sizeof(uint);
        }

        while (offset < data.Length)
        {
            crc = Sse42.Crc32(crc, data[offset]);
            offset++;
        }

        return ~crc;
    }

    /// <summary>Computes CRC32C using ARM64 CRC32C instructions (8 bytes per step).</summary>
    /// <param name="data">Bytes to checksum.</param>
    /// <returns>The 32-bit CRC32C digest.</returns>
    private static uint _ComputeArm64(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFF_FFFFu;
        int offset = 0;
        int end64 = data.Length - sizeof(ulong);
        while (offset <= end64)
        {
            crc = Crc32.Arm64.ComputeCrc32C(crc, BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(offset,
                sizeof(ulong))));
            offset += sizeof(ulong);
        }

        int end32 = data.Length - sizeof(uint);
        if (offset <= end32)
        {
            crc = Crc32.ComputeCrc32C(crc, BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, sizeof(uint))));
            offset += sizeof(uint);
        }

        while (offset < data.Length)
        {
            crc = Crc32.ComputeCrc32C(crc, data[offset]);
            offset++;
        }

        return ~crc;
    }

    /// <summary>Computes CRC32C using 32-bit ARM CRC32C instructions (4 bytes per step).</summary>
    /// <param name="data">Bytes to checksum.</param>
    /// <returns>The 32-bit CRC32C digest.</returns>
    private static uint _ComputeArm32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFF_FFFFu;
        int offset = 0;
        int end32 = data.Length - sizeof(uint);
        while (offset <= end32)
        {
            crc = Crc32.ComputeCrc32C(crc, BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, sizeof(uint))));
            offset += sizeof(uint);
        }

        while (offset < data.Length)
        {
            crc = Crc32.ComputeCrc32C(crc, data[offset]);
            offset++;
        }

        return ~crc;
    }

    #endregion
}

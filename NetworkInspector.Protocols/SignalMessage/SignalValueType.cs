// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.SignalMessage;

/// <summary>
/// How the extracted bit pattern of a signal is read as a number before factor and offset apply; the JSON
/// <c>value_type</c> of a signal (<c>unsigned</c>, <c>signed</c>, <c>float</c>). The default is unsigned.
/// </summary>
/// <remarks>
/// The extractor always returns the bit pattern in the low <c>bit_length</c> bits of a <see cref="ulong"/>; the value
/// type only decides how <see cref="SignalMessageBits.ToPhysical"/> reads that pattern. This keeps one extraction path
/// for all three types and lets value names and the precomputed display table stay keyed by the pattern.
/// </remarks>
/// <seealso cref="SignalMessageBits.ToPhysical"/>
internal enum SignalValueType : byte
{
    /// <summary>Plain binary number: the pattern is the value (0 to 2^bit_length − 1).</summary>
    Unsigned = 0,

    /// <summary>
    /// Two's complement: the top bit of the pattern is the sign, so a pattern of <c>bit_length</c> bits holds
    /// −2^(bit_length−1) to 2^(bit_length−1) − 1 (8 bits: −128 to 127).
    /// </summary>
    Signed = 1,

    /// <summary>
    /// IEEE 754 binary floating point: 32 bits are a single-precision and 64 bits a double-precision value; other bit
    /// lengths are rejected by the compiler.
    /// </summary>
    Float = 2,
}

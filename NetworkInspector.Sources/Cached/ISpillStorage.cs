// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Cached;

/// <summary>
/// Narrow abstraction for temporary sequential-append / positional-read spill block storage.
/// Production uses <see cref="FileSpillStorage"/>; unit tests inject fault-simulating doubles for disk-full and
/// single-bit storage corruption scenarios.
/// </summary>
/// <seealso cref="FileSpillStorage"/>
/// <seealso cref="TieredSpillBackend"/>
internal interface ISpillStorage : IDisposable
{
    /// <summary>Whether the underlying spill storage has been lazily opened.</summary>
    bool IsOpen { get; }

    /// <summary>Total bytes appended to spill storage so far.</summary>
    long WrittenBytes { get; }

    /// <summary>Lazily opens the underlying spill backing store when the first block spills to disk.</summary>
    void EnsureOpen();

    /// <summary>Appends one sealed block sequentially and returns its starting byte offset. Single writer.</summary>
    /// <param name="sealedBlock">Sealed block bytes including the 16-byte header and CRC32C.</param>
    /// <returns>The non-negative byte offset at which <paramref name="sealedBlock"/> was stored.</returns>
    long AppendBlock(ReadOnlySpan<byte> sealedBlock);

    /// <summary>Reads one sealed block positionally from <paramref name="fileOffset"/> into
    /// <paramref name="destination"/>. Thread-safe.</summary>
    /// <param name="fileOffset">Starting byte offset returned by <see cref="AppendBlock"/>.</param>
    /// <param name="destination">Exact-length destination buffer to fill.</param>
    /// <returns><see langword="true"/> when all bytes were read; <see langword="false"/> if disposed or
    /// truncated.</returns>
    bool TryReadBlock(long fileOffset, Span<byte> destination);
}

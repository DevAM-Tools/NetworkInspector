// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Interfaces;

/// <summary>
/// Represents a source of captured network frames (e.g., a live capture device, a pcap file).
/// <para>
/// Implementations feed raw frames into the analysis pipeline via a pull-based model:
/// the consumer calls <see cref="NextFrame"/> in a loop until it returns <c>null</c>.
/// </para>
/// <para>
/// A single source can be used with multiple <see cref="Stack"/> instances for parallel analysis.
/// </para>
/// <para>
/// <b>Thread-safety:</b> The consumer drives <see cref="Start"/> and <see cref="NextFrame"/> from one thread, so an
/// implementation needs no lock for sequential reading (this keeps the per-frame read path lock-free).
/// <see cref="IsRunning"/> may be read from any thread. Concurrent access applies only to the optional interfaces:
/// <see cref="IRandomAccessFrameSource"/> must serve <c>FrameById</c> from any thread, and
/// <see cref="IFrameSourceStatistics"/> counters are readable from any thread. <see cref="IDisposable.Dispose"/> is
/// called by a single owner.
/// </para>
/// </summary>
public interface IFrameSource : IDisposable
{
    /// <summary>Gets the user-friendly display name of the source.</summary>
    string UiName
    {
        get;
    }

    /// <summary>Optional human-readable description shown in the UI.</summary>
    string? Description
    {
        get;
    }

    /// <summary>
    /// Gets an estimate of the total frame count, if known.
    /// <para>
    /// Returns <c>null</c> if the total count is unknown (e.g., live capture).
    /// Used for progress reporting and memory pre-allocation.
    /// </para>
    /// </summary>
    int? EstimatedFrameCount
    {
        get;
    }

    /// <summary>Whether the source is currently capturing.</summary>
    bool IsRunning
    {
        get;
    }

    /// <summary>
    /// Initializes the source and prepares it for frame reading.
    /// <para>
    /// Use this to open files, start capture devices, register frame interfaces, etc.
    /// After this call, <see cref="NextFrame"/> can be called to retrieve frames.
    /// </para>
    /// </summary>
    /// <param name="sourceId">
    /// The unique identifier assigned to this source during registration
    /// via <see cref="FrameInterfaceRegistry.RegisterSource"/>. Use this ID
    /// when registering interfaces with the registry.
    /// </param>
    /// <param name="registry">
    /// The frame interface registry for registering capture interfaces (e.g., "eth0", "wlan0").
    /// </param>
    /// <exception cref="InvalidOperationException">The source has already started. Create a fresh source for another
    /// capture.</exception>
    /// <exception cref="ObjectDisposedException">The source has been disposed.</exception>
    void Start(FrameSourceId sourceId, FrameInterfaceRegistry registry);

    /// <summary>
    /// Reads the next frame from the source.
    /// <para>
    /// Returns the next available frame, or <c>null</c> when no more frames are available
    /// (end of file, capture stopped, etc.). Implementations should clean up resources
    /// when returning <c>null</c>.
    /// </para>
    /// </summary>
    /// <returns>
    /// The next <see cref="Frame"/>, or <c>null</c> if the source is exhausted.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The source has not been started via <see cref="Start"/>, or the next frame ID would
    /// exceed <see cref="Ids.ArrayIndexIdRange.MaxValue"/>.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> was cancelled.
    /// </exception>
    /// <param name="cancellationToken">Token that can be used to cancel the read operation.</param>
    Frame? NextFrame(CancellationToken cancellationToken = default);
}

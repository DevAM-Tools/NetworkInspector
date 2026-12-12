// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Interfaces;

/// <summary>
/// An exporter that supports configurable error tolerance.
/// <para>
/// In <see cref="ErrorToleranceMode.Tolerant"/> mode: recoverable errors (unsupported types, malformed data) skip the
/// frame/packet, increment <see cref="IExporterStatistics.SkippedCount"/>, raise <see cref="ItemSkipped"/>, and
/// continue. Non-fatal advisories raise <see cref="ItemSkipped"/> without incrementing
/// <see cref="IExporterStatistics.SkippedCount"/> or aborting. Fatal errors (I/O failure, initialization) always
/// raise <see cref="ItemSkipped"/> and abort regardless of mode.
/// </para>
/// <para>
/// In <see cref="ErrorToleranceMode.Strict"/> mode: the first recoverable or fatal error raises
/// <see cref="ItemSkipped"/> once for the triggering error and aborts the export (<c>OnFrame</c>/<c>OnPacket</c>
/// returns <c>false</c>). Non-fatal advisories never abort or count as skipped.
/// </para>
/// </summary>
public interface IErrorTolerantExporter : IExporterStatistics, IExportByteProgress
{
    /// <summary>Gets or sets the error tolerance mode. Default: <see cref="ErrorToleranceMode.Tolerant"/>.</summary>
    ErrorToleranceMode ErrorTolerance
    {
        get; set;
    }

    /// <summary>
    /// Event raised when an item is skipped, a non-fatal advisory is reported, or an error aborts the export.
    /// In <see cref="ErrorToleranceMode.Tolerant"/> mode this fires for every skip, advisory, and fatal error;
    /// in <see cref="ErrorToleranceMode.Strict"/> mode it fires once for the triggering error before aborting
    /// (and for non-fatal advisories).
    /// <para>
    /// Raised synchronously on the thread that drives the export, so a subscriber runs on the export path and
    /// should return quickly. The exporters are single-threaded (see <see cref="IExporterStatistics"/>), so no
    /// synchronization of the event itself is needed.
    /// </para>
    /// </summary>
    event EventHandler<ExportErrorEventArgs>? ItemSkipped;
}

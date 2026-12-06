// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Json;

/// <summary>
/// Defines the JSON output format for the <see cref="JsonExporter"/>.
/// <para>
/// <see cref="Compact"/>, <see cref="Pretty"/>, and <see cref="Array"/> write one JSON array of packet objects;
/// <see cref="Lines"/> writes one standalone newline-terminated JSON object per packet (NDJSON, zero bytes when empty).
/// The packet timestamp is an integer number of nanoseconds since the Unix epoch. Such values exceed 2^53, so consumers
/// that parse JSON numbers as IEEE doubles lose precision.
/// </para>
/// </summary>
public enum JsonExportFormat
{
    /// <summary>Compact format with short keys and same-as-previous deduplication inside a JSON array.</summary>
    Compact = 0,

    /// <summary>Pretty-printed format with full keys and 2-space indentation inside a JSON array.</summary>
    Pretty = 1,

    /// <summary>Flat JSON format with full keys and no indentation inside a JSON array.</summary>
    Array = 2,

    /// <summary>
    /// Newline-delimited JSON (NDJSON): one standalone UTF-8 JSON object per packet terminated by <c>\n</c>,
    /// with no outer array brackets or commas.
    /// </summary>
    Lines = 3,
}

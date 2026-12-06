// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core;

/// <summary>Writes every <see cref="DateTimeOffset"/> of the base JSON as UTC in ISO 8601 with <c>Z</c>
/// (<c>2026-11-16T13:05:09Z</c>, fractions only when present); reads any ISO 8601 time with an offset.</summary>
/// <remarks>Why: agent answers carry one time form whatever the host's zone or the value's offset, so an agent compares
/// times as
/// text and never sees a display zone. Reading stays lenient on the offset form (<c>+00:00</c>, <c>+01:00</c>) so files
/// and
/// parameters written before keep working. Perf: formats into a stack buffer; no allocation per value. Stateless;
/// thread-safe.
/// Related: <see cref="BaseJson.Options"/> (the one setup that adds it).</remarks>
internal sealed class UtcTimeJsonConverter : JsonConverter<DateTimeOffset>
{
    /// <summary>The written form: seconds always, up to seven fraction digits only when not zero.</summary>
    private const string _Format = "yyyy'-'MM'-'dd'T'HH':'mm':'ss.FFFFFFF'Z'";

    /// <inheritdoc/>
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetDateTimeOffset();

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        // 28 bytes hold the longest form (20 + '.' + 7 digits); the format never writes more.
        Span<byte> buffer = stackalloc byte[32];
        bool written = value.UtcDateTime.TryFormat(buffer, out int length, _Format, CultureInfo.InvariantCulture);
        Debug.Assert(written, "The UTC form fits 32 bytes.");
        writer.WriteStringValue(buffer[..length]);
    }
}

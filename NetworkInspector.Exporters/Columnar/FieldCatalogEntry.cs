// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Columnar;

/// <summary>
/// Metadata for one field column in a <see cref="ColumnarPacketBatch"/>, describing how the
/// column should be named and typed in a columnar sink (Parquet file, DuckDB table, PBF
/// field column). Derived from Core <see cref="FieldInfo"/> plus a stable per-field
/// <see cref="TableName"/> for analytics sinks.
/// <para>
/// <see cref="FieldIdValue"/> and <see cref="ProtocolIdValue"/> are bare <see cref="int"/>s
/// (Core <c>FieldId.Value</c> / <c>ProtocolId.Value</c>) at the analytics boundary so sink
/// schemas remain primitive integers without wrapper types.
/// </para>
/// </summary>
/// <param name="FieldIdValue">The registered field identifier.</param>
/// <param name="Name">Machine-readable field name (e.g. "ip.src").</param>
/// <param name="UiName">Human-readable display name (e.g. "Source Address").</param>
/// <param name="FieldType">The data type of values stored in this field.</param>
/// <param name="ProtocolIdValue">Identifier of the protocol that owns this field, or -1 if unknown.</param>
/// <param name="TableName">
/// <c>field_{FieldIdValue}</c> for a field with a value table; <see langword="null"/> for a structure node (protocol,
/// group)
/// that only appears in the topology.
/// </param>
/// <param name="Description">
/// Optional field description from <see cref="FieldInfo.Description"/>; <see langword="null"/> when the field has none
/// or is
/// not registered. Written as the last (nullable) catalog column so existing column positions stay stable.
/// </param>
internal sealed record FieldCatalogEntry(
    int FieldIdValue,
    string Name,
    string UiName,
    FieldType FieldType,
    int ProtocolIdValue,
    string? TableName,
    string? Description)
{
    internal static FieldCatalogEntry FromSelection(FieldSelection selection, SelectedField field)
    {
        FieldInfo? info = selection.Stack.GetField(field.Id);
        return new(field.Id.Value, field.Name, info?.UiName ?? field.Name, field.FieldType,
            info?.ProtocolId.Value ?? -1, Invariant($"field_{field.Id.Value}"), info?.Description);
    }
}

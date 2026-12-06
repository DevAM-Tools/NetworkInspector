// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sessions;

/// <summary>
/// Name-based construction request for a session value cache.
/// Session validates each name with <see cref="NameValidation.IsValidName"/> (same rule as
/// stack registration), then resolves with <see cref="Stack.GetFieldId"/> /
/// <see cref="Stack.GetIndexGroupId"/> so Restart can rebind the same request to a new stack.
/// A request must name at least one field or group, or set <see cref="RecordAllFields"/>; the value cache rejects an
/// empty one, and the session reports that as <see cref="SessionErrorCode.ValueCacheInvalidRequest"/>.
/// </summary>
public sealed class ValueCacheRequest
{
    #region Properties

    /// <summary>
    /// When true, every field that actually appears gets a payload series. Unused stack fields stay
    /// absent. Explicit <see cref="Fields"/> still add custom-text / custom-representation series
    /// and override capture mode.
    /// </summary>
    public bool RecordAllFields { get; init; }

    /// <summary>
    /// Capture mode used for <see cref="FieldNames"/> shorthand, <see cref="GroupNames"/> expansion,
    /// and <see cref="RecordAllFields"/> payload series.
    /// </summary>
    public ValueCaptureMode DefaultCaptureMode { get; init; } = ValueCaptureMode.FirstOccurrence;

    /// <summary>Shorthand: each name becomes a payload series with <see cref="DefaultCaptureMode"/>.</summary>
    public IReadOnlyList<string> FieldNames { get; init; } = [];

    /// <summary>
    /// Index-group names expanded to payload-only series with <see cref="DefaultCaptureMode"/>.
    /// An explicit <see cref="Fields"/> entry for the same field wins.
    /// </summary>
    public IReadOnlyList<string> GroupNames { get; init; } = [];

    /// <summary>
    /// Explicit fields including CustomText / CustomRepresentation flags.
    /// A <see cref="Fields"/> entry for the same name overrides the shorthand <see cref="FieldNames"/> row.
    /// </summary>
    public IReadOnlyList<ValueCacheFieldRequest> Fields { get; init; } = [];

    /// <summary>
    /// When true, <see cref="RecordAllFields"/> also creates presence series for
    /// <see cref="FieldType.None"/> containers. Default false.
    /// </summary>
    public bool RecordContainerPresence { get; init; }

    /// <summary>
    /// Log₂ of rows per inner column chunk. Default 12 (4096). Allowed range 4…20 (the bounds of
    /// <c>ValueCacheBuildOptions</c>). This property does not validate: an out-of-range value is rejected when the
    /// session builds the cache, and surfaces as a <see cref="SessionException"/> with
    /// <see cref="SessionErrorCode.ValueCacheInvalidRequest"/>. A smaller shift suits short captures, so the first
    /// chunk of
    /// a series is not 4096 slots.
    /// </summary>
    public int ChunkShift { get; init; } = 12;

    /// <summary>Captures the settings and name lists used for registration and every later restart.</summary>
    internal ValueCacheRequest Snapshot()
    {
        if (FieldNames is null || GroupNames is null || Fields is null)
        {
            throw new SessionException(SessionErrorCode.ValueCacheInvalidRequest, "Value-cache request lists must be present.");
        }
        ValueCacheFieldRequest[] fields = [.. Fields];
        if (Array.IndexOf(fields, null!) >= 0)
        {
            throw new SessionException(SessionErrorCode.ValueCacheInvalidRequest, "Value-cache field entries must be present.");
        }
        return new ValueCacheRequest
        {
            RecordAllFields = RecordAllFields,
            RecordContainerPresence = RecordContainerPresence,
            DefaultCaptureMode = DefaultCaptureMode,
            ChunkShift = ChunkShift,
            FieldNames = [.. FieldNames],
            GroupNames = [.. GroupNames],
            Fields = fields,
        };
    }

    #endregion
}

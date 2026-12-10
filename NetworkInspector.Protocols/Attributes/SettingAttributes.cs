// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Attributes;

/// <summary>
/// Marks a boolean field as a setting that is registered and loaded at startup.
/// The source generator registers this setting in <c>RegisterFields()</c> and, at the end of the same method,
/// copies its current value from the builder's settings manager into the annotated field (falling back to
/// <see cref="Default"/>). The value is therefore already populated when the <c>_RegisterFieldsCustom</c> hook runs
/// and the generated code never assigns it again: it is a snapshot taken while the stack is built, not a live binding.
/// </summary>
/// <remarks>Initializes a new bool setting attribute.</remarks>
/// <param name="name">Machine-readable setting name.</param>
/// <param name="uiName">Human-readable UI name.</param>
/// <param name="groupName">Setting group name.</param>
[AttributeUsage(AttributeTargets.Field)]
public sealed class BoolSettingAttribute(string name, string uiName, string groupName) : Attribute
{
    /// <summary>Machine-readable setting name (e.g., "tcp.verify_checksum").</summary>
    public string Name { get; } = name;

    /// <summary>Human-readable UI name.</summary>
    public string UiName { get; } = uiName;

    /// <summary>Setting group name for UI grouping.</summary>
    public string GroupName { get; } = groupName;

    /// <summary>Default value when no override is configured.</summary>
    public bool Default
    {
        get; set;
    }

    /// <summary>Optional description text.</summary>
    public string? Description
    {
        get; set;
    }
}

/// <summary>
/// Marks a string field as a setting that is registered and loaded at startup.
/// </summary>
/// <remarks>Initializes a new string setting attribute.</remarks>
/// <param name="name">Machine-readable setting name.</param>
/// <param name="uiName">Human-readable UI name.</param>
/// <param name="groupName">Setting group name.</param>
[AttributeUsage(AttributeTargets.Field)]
public sealed class StringSettingAttribute(string name, string uiName, string groupName) : Attribute
{
    /// <summary>Machine-readable setting name.</summary>
    public string Name { get; } = name;

    /// <summary>Human-readable UI name.</summary>
    public string UiName { get; } = uiName;

    /// <summary>Setting group name for UI grouping.</summary>
    public string GroupName { get; } = groupName;

    /// <summary>Default value when no override is configured.</summary>
    public string Default { get; set; } = "";

    /// <summary>Optional description text.</summary>
    public string? Description
    {
        get; set;
    }

    /// <summary>Optional one-line input hint shown while the editor is empty.</summary>
    public string? Placeholder
    {
        get; set;
    }
}

/// <summary>
/// Marks a string field as a path setting that is registered and loaded at startup.
/// </summary>
/// <remarks>Initializes a new path setting attribute.</remarks>
/// <param name="name">Machine-readable setting name.</param>
/// <param name="uiName">Human-readable UI name.</param>
/// <param name="groupName">Setting group name.</param>
/// <param name="kind">What the path names: an existing file, a new file, a folder, or a file or folder.</param>
[AttributeUsage(AttributeTargets.Field)]
public sealed class PathSettingAttribute(string name, string uiName, string groupName, SettingPathKind kind) : Attribute
{
    /// <summary>Machine-readable setting name (e.g., "can.config_file").</summary>
    public string Name { get; } = name;

    /// <summary>Human-readable UI name.</summary>
    public string UiName { get; } = uiName;

    /// <summary>Setting group name for UI grouping.</summary>
    public string GroupName { get; } = groupName;

    /// <summary>What the path names.</summary>
    public SettingPathKind Kind { get; } = kind;

    /// <summary>Default path when no override is configured (empty means not set).</summary>
    public string Default { get; set; } = "";

    /// <summary>Optional file filters (<c>*.ext</c>); not allowed when <see cref="Kind"/> is
    /// <see cref="SettingPathKind.Folder"/>.</summary>
    public string[]? Filters
    {
        get; set;
    }

    /// <summary>Whether relative paths are accepted; default <see langword="false"/>.</summary>
    public bool AllowRelative
    {
        get; set;
    }

    /// <summary>Optional description text.</summary>
    public string? Description
    {
        get; set;
    }

    /// <summary>Optional one-line input hint shown while the editor is empty.</summary>
    public string? Placeholder
    {
        get; set;
    }
}

/// <summary>
/// Marks a <c>string[]</c> field as a path-array setting that is registered and loaded at startup.
/// </summary>
/// <remarks>Initializes a new path-array setting attribute.</remarks>
/// <param name="name">Machine-readable setting name (e.g., "can.config_files").</param>
/// <param name="uiName">Human-readable UI name.</param>
/// <param name="groupName">Setting group name.</param>
/// <param name="kind">What each path names: an existing file, a new file, a folder, or a file or folder.</param>
[AttributeUsage(AttributeTargets.Field)]
public sealed class PathArraySettingAttribute(
    string name, string uiName, string groupName, SettingPathKind kind) : Attribute
{
    /// <summary>Machine-readable setting name (e.g., "can.config_files").</summary>
    public string Name { get; } = name;

    /// <summary>Human-readable UI name.</summary>
    public string UiName { get; } = uiName;

    /// <summary>Setting group name for UI grouping.</summary>
    public string GroupName { get; } = groupName;

    /// <summary>What each path names.</summary>
    public SettingPathKind Kind { get; } = kind;

    /// <summary>Default paths when no override is configured.</summary>
    public string[] Default { get; set; } = [];

    /// <summary>Optional file filters (<c>*.ext</c>); not allowed when <see cref="Kind"/> is
    /// <see cref="SettingPathKind.Folder"/>.</summary>
    public string[]? Filters
    {
        get; set;
    }

    /// <summary>Optional description text.</summary>
    public string? Description
    {
        get; set;
    }

    /// <summary>Optional one-line input hint shown in the list add field while empty.</summary>
    public string? Placeholder
    {
        get; set;
    }
}

/// <summary>
/// Marks a <see cref="double"/> field as an F64 setting that is registered and loaded at startup.
/// Supports optional min/max range validation.
/// </summary>
/// <remarks>Initializes a new F64 setting attribute.</remarks>
/// <param name="name">Machine-readable setting name.</param>
/// <param name="uiName">Human-readable UI name.</param>
/// <param name="groupName">Setting group name.</param>
[AttributeUsage(AttributeTargets.Field)]
public sealed class F64SettingAttribute(string name, string uiName, string groupName) : Attribute
{
    /// <summary>Machine-readable setting name.</summary>
    public string Name { get; } = name;

    /// <summary>Human-readable UI name.</summary>
    public string UiName { get; } = uiName;

    /// <summary>Setting group name for UI grouping.</summary>
    public string GroupName { get; } = groupName;

    /// <summary>Default value when no override is configured.</summary>
    public double Default
    {
        get; set;
    }

    /// <summary>Optional minimum allowed value. <see cref="double.NaN"/> (the default) means no lower bound.</summary>
    public double Min { get; set; } = double.NaN;

    /// <summary>Optional maximum allowed value. <see cref="double.NaN"/> (the default) means no upper bound.</summary>
    public double Max { get; set; } = double.NaN;

    /// <summary>Optional description text.</summary>
    public string? Description
    {
        get; set;
    }

    /// <summary>Optional one-line input hint shown while the editor is empty.</summary>
    public string? Placeholder
    {
        get; set;
    }
}

/// <summary>
/// Marks a <see cref="ulong"/> field as a U64 setting that is registered and loaded at startup.
/// Supports optional min/max range validation.
/// </summary>
/// <remarks>Initializes a new U64 setting attribute.</remarks>
/// <param name="name">Machine-readable setting name.</param>
/// <param name="uiName">Human-readable UI name.</param>
/// <param name="groupName">Setting group name.</param>
[AttributeUsage(AttributeTargets.Field)]
public sealed class U64SettingAttribute(string name, string uiName, string groupName) : Attribute
{
    /// <summary>Machine-readable setting name.</summary>
    public string Name { get; } = name;

    /// <summary>Human-readable UI name.</summary>
    public string UiName { get; } = uiName;

    /// <summary>Setting group name for UI grouping.</summary>
    public string GroupName { get; } = groupName;

    /// <summary>Default value when no override is configured.</summary>
    public ulong Default
    {
        get; set;
    }

    /// <summary>Whether <see cref="Min"/> is set. Set this to <see langword="true"/> together with <see cref="Min"/>
    /// to enable lower-bound validation. A flag is needed because every <see cref="ulong"/> (including 0) is a
    /// legal bound, so there is no "unset" sentinel value like <see cref="double.NaN"/> for the floating-point
    /// settings.</summary>
    public bool HasMin
    {
        get; set;
    }

    /// <summary>Optional minimum allowed value. Only applied when <see cref="HasMin"/> is
    /// <see langword="true"/>.</summary>
    public ulong Min
    {
        get; set;
    }

    /// <summary>Whether <see cref="Max"/> is set. Set this to <see langword="true"/> together with <see cref="Max"/>
    /// to enable upper-bound validation.</summary>
    public bool HasMax
    {
        get; set;
    }

    /// <summary>Optional maximum allowed value. Only applied when <see cref="HasMax"/> is
    /// <see langword="true"/>.</summary>
    public ulong Max
    {
        get; set;
    }

    /// <summary>Optional description text.</summary>
    public string? Description
    {
        get; set;
    }

    /// <summary>Optional one-line input hint shown while the editor is empty.</summary>
    public string? Placeholder
    {
        get; set;
    }
}

/// <summary>
/// Marks a <see cref="long"/> field as an I64 setting that is registered and loaded at startup.
/// Supports optional min/max range validation.
/// </summary>
/// <remarks>Initializes a new I64 setting attribute.</remarks>
/// <param name="name">Machine-readable setting name.</param>
/// <param name="uiName">Human-readable UI name.</param>
/// <param name="groupName">Setting group name.</param>
[AttributeUsage(AttributeTargets.Field)]
public sealed class I64SettingAttribute(string name, string uiName, string groupName) : Attribute
{
    /// <summary>Machine-readable setting name.</summary>
    public string Name { get; } = name;

    /// <summary>Human-readable UI name.</summary>
    public string UiName { get; } = uiName;

    /// <summary>Setting group name for UI grouping.</summary>
    public string GroupName { get; } = groupName;

    /// <summary>Default value when no override is configured.</summary>
    public long Default
    {
        get; set;
    }

    /// <summary>Whether <see cref="Min"/> is set. Set this to <see langword="true"/> together with <see cref="Min"/>
    /// to enable lower-bound validation.</summary>
    public bool HasMin
    {
        get; set;
    }

    /// <summary>Optional minimum allowed value. Only applied when <see cref="HasMin"/> is
    /// <see langword="true"/>.</summary>
    public long Min
    {
        get; set;
    }

    /// <summary>Whether <see cref="Max"/> is set. Set this to <see langword="true"/> together with <see cref="Max"/>
    /// to enable upper-bound validation.</summary>
    public bool HasMax
    {
        get; set;
    }

    /// <summary>Optional maximum allowed value. Only applied when <see cref="HasMax"/> is
    /// <see langword="true"/>.</summary>
    public long Max
    {
        get; set;
    }

    /// <summary>Optional description text.</summary>
    public string? Description
    {
        get; set;
    }

    /// <summary>Optional one-line input hint shown while the editor is empty.</summary>
    public string? Placeholder
    {
        get; set;
    }
}

/// <summary>
/// Marks a <c>byte[]</c> field as a bytes setting that is registered and loaded at startup.
/// </summary>
/// <remarks>Initializes a new bytes setting attribute.</remarks>
/// <param name="name">Machine-readable setting name.</param>
/// <param name="uiName">Human-readable UI name.</param>
/// <param name="groupName">Setting group name.</param>
[AttributeUsage(AttributeTargets.Field)]
public sealed class BytesSettingAttribute(string name, string uiName, string groupName) : Attribute
{
    /// <summary>Machine-readable setting name.</summary>
    public string Name { get; } = name;

    /// <summary>Human-readable UI name.</summary>
    public string UiName { get; } = uiName;

    /// <summary>Setting group name for UI grouping.</summary>
    public string GroupName { get; } = groupName;

    /// <summary>
    /// Optional default value expressed as an even-length uppercase hexadecimal string (e.g. <c>"0102AABB"</c>).
    /// Each pair of characters represents one byte. Leave empty for an empty-array default.
    /// </summary>
    public string DefaultHex { get; set; } = "";

    /// <summary>Optional description text.</summary>
    public string? Description
    {
        get; set;
    }

    /// <summary>Optional one-line input hint shown while the editor is empty.</summary>
    public string? Placeholder
    {
        get; set;
    }
}

/// <summary>
/// Marks a <see cref="ulong"/> field as an enum setting that is registered and loaded at startup.
/// The allowed values must be specified as a semicolon-delimited list of <c>Name=Value</c> pairs
/// in the <see cref="AllowedValues"/> property (e.g., <c>"Off=0;Low=1;High=2"</c>).
/// </summary>
/// <remarks>Initializes a new enum setting attribute.</remarks>
/// <param name="name">Machine-readable setting name.</param>
/// <param name="uiName">Human-readable UI name.</param>
/// <param name="groupName">Setting group name.</param>
[AttributeUsage(AttributeTargets.Field)]
public sealed class EnumSettingAttribute(string name, string uiName, string groupName) : Attribute
{
    /// <summary>Machine-readable setting name.</summary>
    public string Name { get; } = name;

    /// <summary>Human-readable UI name.</summary>
    public string UiName { get; } = uiName;

    /// <summary>Setting group name for UI grouping.</summary>
    public string GroupName { get; } = groupName;

    /// <summary>Default numeric value when no override is configured.</summary>
    public ulong Default
    {
        get; set;
    }

    /// <summary>
    /// Semicolon-delimited list of <c>Name=Value</c> pairs defining allowed enum values.
    /// Example: <c>"Off=0;Low=1;Medium=2;High=3"</c>.
    /// </summary>
    public string AllowedValues { get; set; } = "";

    /// <summary>Optional description text.</summary>
    public string? Description
    {
        get; set;
    }
}

/// <summary>
/// Marks a <c>bool[]</c> field as a boolean array setting that is registered and loaded at startup.
/// </summary>
/// <remarks>Initializes a new bool-array setting attribute.</remarks>
/// <param name="name">Machine-readable setting name.</param>
/// <param name="uiName">Human-readable UI name.</param>
/// <param name="groupName">Setting group name.</param>
[AttributeUsage(AttributeTargets.Field)]
public sealed class BoolArraySettingAttribute(string name, string uiName, string groupName) : Attribute
{
    /// <summary>Machine-readable setting name.</summary>
    public string Name { get; } = name;

    /// <summary>Human-readable UI name.</summary>
    public string UiName { get; } = uiName;

    /// <summary>Setting group name for UI grouping.</summary>
    public string GroupName { get; } = groupName;

    /// <summary>Default value when no override is configured.</summary>
    public bool[] Default { get; set; } = [];

    /// <summary>Optional description text.</summary>
    public string? Description
    {
        get; set;
    }
}

/// <summary>
/// Marks a <c>string[]</c> field as a string array setting that is registered and loaded at startup.
/// </summary>
/// <remarks>Initializes a new string-array setting attribute.</remarks>
/// <param name="name">Machine-readable setting name.</param>
/// <param name="uiName">Human-readable UI name.</param>
/// <param name="groupName">Setting group name.</param>
[AttributeUsage(AttributeTargets.Field)]
public sealed class StringArraySettingAttribute(string name, string uiName, string groupName) : Attribute
{
    /// <summary>Machine-readable setting name.</summary>
    public string Name { get; } = name;

    /// <summary>Human-readable UI name.</summary>
    public string UiName { get; } = uiName;

    /// <summary>Setting group name for UI grouping.</summary>
    public string GroupName { get; } = groupName;

    /// <summary>Default value when no override is configured.</summary>
    public string[] Default { get; set; } = [];

    /// <summary>Optional description text.</summary>
    public string? Description
    {
        get; set;
    }

    /// <summary>Optional one-line input hint shown in the list add field while empty.</summary>
    public string? Placeholder
    {
        get; set;
    }
}

/// <summary>
/// Marks a <c>double[]</c> field as an F64 array setting that is registered and loaded at startup.
/// Optional <see cref="Min"/>/<see cref="Max"/> apply to each element.
/// </summary>
/// <remarks>Initializes a new F64-array setting attribute.</remarks>
/// <param name="name">Machine-readable setting name.</param>
/// <param name="uiName">Human-readable UI name.</param>
/// <param name="groupName">Setting group name.</param>
[AttributeUsage(AttributeTargets.Field)]
public sealed class F64ArraySettingAttribute(string name, string uiName, string groupName) : Attribute
{
    /// <summary>Machine-readable setting name.</summary>
    public string Name { get; } = name;

    /// <summary>Human-readable UI name.</summary>
    public string UiName { get; } = uiName;

    /// <summary>Setting group name for UI grouping.</summary>
    public string GroupName { get; } = groupName;

    /// <summary>Default value when no override is configured.</summary>
    public double[] Default { get; set; } = [];

    /// <summary>Optional minimum allowed value for each element. <see cref="double.NaN"/> (the default) means no lower
    /// bound.</summary>
    public double Min { get; set; } = double.NaN;

    /// <summary>Optional maximum allowed value for each element. <see cref="double.NaN"/> (the default) means no upper
    /// bound.</summary>
    public double Max { get; set; } = double.NaN;

    /// <summary>Optional description text.</summary>
    public string? Description
    {
        get; set;
    }

    /// <summary>Optional one-line input hint shown in the list add field while empty.</summary>
    public string? Placeholder
    {
        get; set;
    }
}

/// <summary>
/// Marks a <c>ulong[]</c> field as a U64 array setting that is registered and loaded at startup.
/// Optional min/max apply to each element when <see cref="HasMin"/>/<see cref="HasMax"/> are set.
/// </summary>
/// <remarks>Initializes a new U64-array setting attribute.</remarks>
/// <param name="name">Machine-readable setting name.</param>
/// <param name="uiName">Human-readable UI name.</param>
/// <param name="groupName">Setting group name.</param>
[AttributeUsage(AttributeTargets.Field)]
public sealed class U64ArraySettingAttribute(string name, string uiName, string groupName) : Attribute
{
    /// <summary>Machine-readable setting name.</summary>
    public string Name { get; } = name;

    /// <summary>Human-readable UI name.</summary>
    public string UiName { get; } = uiName;

    /// <summary>Setting group name for UI grouping.</summary>
    public string GroupName { get; } = groupName;

    /// <summary>Default value when no override is configured.</summary>
    public ulong[] Default { get; set; } = [];

    /// <summary>Whether <see cref="Min"/> is set. Set this to <see langword="true"/> together with <see cref="Min"/>
    /// to enable per-element lower-bound validation.</summary>
    public bool HasMin
    {
        get; set;
    }

    /// <summary>Optional minimum allowed value for each element. Only applied when <see cref="HasMin"/> is
    /// <see langword="true"/>.</summary>
    public ulong Min
    {
        get; set;
    }

    /// <summary>Whether <see cref="Max"/> is set. Set this to <see langword="true"/> together with <see cref="Max"/>
    /// to enable per-element upper-bound validation.</summary>
    public bool HasMax
    {
        get; set;
    }

    /// <summary>Optional maximum allowed value for each element. Only applied when <see cref="HasMax"/> is
    /// <see langword="true"/>.</summary>
    public ulong Max
    {
        get; set;
    }

    /// <summary>Optional description text.</summary>
    public string? Description
    {
        get; set;
    }

    /// <summary>Optional one-line input hint shown in the list add field while empty.</summary>
    public string? Placeholder
    {
        get; set;
    }
}

/// <summary>
/// Marks a <c>long[]</c> field as an I64 array setting that is registered and loaded at startup.
/// Optional min/max apply to each element when <see cref="HasMin"/>/<see cref="HasMax"/> are set.
/// </summary>
/// <remarks>Initializes a new I64-array setting attribute.</remarks>
/// <param name="name">Machine-readable setting name.</param>
/// <param name="uiName">Human-readable UI name.</param>
/// <param name="groupName">Setting group name.</param>
[AttributeUsage(AttributeTargets.Field)]
public sealed class I64ArraySettingAttribute(string name, string uiName, string groupName) : Attribute
{
    /// <summary>Machine-readable setting name.</summary>
    public string Name { get; } = name;

    /// <summary>Human-readable UI name.</summary>
    public string UiName { get; } = uiName;

    /// <summary>Setting group name for UI grouping.</summary>
    public string GroupName { get; } = groupName;

    /// <summary>Default value when no override is configured.</summary>
    public long[] Default { get; set; } = [];

    /// <summary>Whether <see cref="Min"/> is set. Set this to <see langword="true"/> together with <see cref="Min"/>
    /// to enable per-element lower-bound validation.</summary>
    public bool HasMin
    {
        get; set;
    }

    /// <summary>Optional minimum allowed value for each element. Only applied when <see cref="HasMin"/> is
    /// <see langword="true"/>.</summary>
    public long Min
    {
        get; set;
    }

    /// <summary>Whether <see cref="Max"/> is set. Set this to <see langword="true"/> together with <see cref="Max"/>
    /// to enable per-element upper-bound validation.</summary>
    public bool HasMax
    {
        get; set;
    }

    /// <summary>Optional maximum allowed value for each element. Only applied when <see cref="HasMax"/> is
    /// <see langword="true"/>.</summary>
    public long Max
    {
        get; set;
    }

    /// <summary>Optional description text.</summary>
    public string? Description
    {
        get; set;
    }

    /// <summary>Optional one-line input hint shown in the list add field while empty.</summary>
    public string? Placeholder
    {
        get; set;
    }
}

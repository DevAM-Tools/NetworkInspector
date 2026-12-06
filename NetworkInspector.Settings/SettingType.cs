// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings;

/// <summary>
/// Type discriminant for setting values.
/// </summary>
public enum SettingType : byte
{
    #region Setting types

    /// <summary>Boolean value.</summary>
    Bool = 0,

    /// <summary>String value.</summary>
    String = 1,

    /// <summary>64-bit floating-point value.</summary>
    F64 = 2,

    /// <summary>Unsigned 64-bit integer value.</summary>
    U64 = 3,

    /// <summary>Signed 64-bit integer value.</summary>
    I64 = 4,

    /// <summary>Raw byte array value.</summary>
    Bytes = 5,

    /// <summary>Named enum value with a numeric representation.</summary>
    Enum = 6,

    /// <summary>Homogeneous array of boolean values.</summary>
    BoolArray = 7,

    /// <summary>Homogeneous array of strings.</summary>
    StringArray = 8,

    /// <summary>Homogeneous array of 64-bit floating-point values.</summary>
    F64Array = 9,

    /// <summary>Homogeneous array of unsigned 64-bit integers.</summary>
    U64Array = 10,

    /// <summary>Homogeneous array of signed 64-bit integers.</summary>
    I64Array = 11,

    /// <summary>
    /// A limit (<see cref="LimitValue"/>): a number in the base unit of its <see cref="LimitDefinition"/>, or off.
    /// Only settings created from a definition have this type.
    /// </summary>
    Limit = 12,

    /// <summary>A single file or folder path (stored as a <see cref="SettingValue.String"/>).</summary>
    Path = 13,

    /// <summary>An ordered list of fully qualified file or folder paths (stored as a
    /// <see cref="SettingValue.StringArray"/>).</summary>
    PathArray = 14,

    #endregion
}

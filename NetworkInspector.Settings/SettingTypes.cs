// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings;

/// <summary>Maps declared setting types to their underlying <see cref="SettingValue"/> storage type. Stateless;
/// thread-safe.</summary>
internal static class SettingTypes
{
    /// <summary>The <see cref="SettingValue.Type"/> that holds values of a setting declared with
    /// <paramref name="type"/>: <see cref="SettingType.Path"/> uses <see cref="SettingType.String"/>,
    /// <see cref="SettingType.PathArray"/> uses <see cref="SettingType.StringArray"/>, and every other type uses
    /// itself.</summary>
    /// <param name="type">The declared setting type.</param>
    /// <returns>The value storage type.</returns>
    internal static SettingType ValueTypeOf(SettingType type) => type switch
    {
        SettingType.Path => SettingType.String,
        SettingType.PathArray => SettingType.StringArray,
        _ => type,
    };
}

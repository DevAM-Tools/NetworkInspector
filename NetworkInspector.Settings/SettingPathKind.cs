// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings;

/// <summary>What a <see cref="SettingType.Path"/> or <see cref="SettingType.PathArray"/> setting refers to.</summary>
public enum SettingPathKind : byte
{
    /// <summary>An existing file to open.</summary>
    ExistingFile = 0,

    /// <summary>A file to create or overwrite.</summary>
    NewFile = 1,

    /// <summary>A folder (directory).</summary>
    Folder = 2,

    /// <summary>Either a file or a folder.</summary>
    FileOrFolder = 3,
}

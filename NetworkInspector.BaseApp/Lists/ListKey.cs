// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>The keys a list handles. Sync: the names <c>keyName()</c> of <c>VirtualList.razor.js</c> sends and
/// <see cref="ListInput.TryReadKey"/>.</summary>
internal enum ListKey : byte
{
    /// <summary>One row up.</summary>
    Up,

    /// <summary>One row down.</summary>
    Down,

    /// <summary>One view up.</summary>
    PageUp,

    /// <summary>One view down.</summary>
    PageDown,

    /// <summary>The first row.</summary>
    Home,

    /// <summary>The last row.</summary>
    End,

    /// <summary>Selects the keyboard row (toggles it with <see cref="ListModifiers.Toggle"/>).</summary>
    Space,

    /// <summary>Selects every row (Ctrl+A or Cmd+A).</summary>
    SelectAll,

    /// <summary>Copies the selection (Ctrl+C or Cmd+C).</summary>
    Copy,

    /// <summary>Opens the row menu at the keyboard row.</summary>
    Menu,

    /// <summary>Asks the owner to open the keyboard row (<c>VirtualList.OnEnter</c>); the module sends it only for a
    /// list whose
    /// owner listens.</summary>
    Enter,
}

/// <summary>The modifier keys of a list input. Sync: <c>modifierBits()</c> of <c>VirtualList.razor.js</c> and
/// <see cref="ListInput.ReadModifiers"/>.</summary>
[Flags]
internal enum ListModifiers : byte
{
    /// <summary>No modifier.</summary>
    None = 0,

    /// <summary>Shift: extends a range from the anchor.</summary>
    Shift = 1,

    /// <summary>Ctrl, or Cmd on macOS: toggles one row.</summary>
    Toggle = 2,

    /// <summary>Alt.</summary>
    Alt = 4,
}

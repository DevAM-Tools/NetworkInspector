// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>Reads every row of a message view for assertions.</summary>
internal static class MessageReads
{
    /// <summary>Copies all rows of <paramref name="hub"/>'s current view, newest first.</summary>
    /// <param name="hub">The message hub.</param>
    /// <returns>The rows; fewer than the view counted when the ring overwrote rows during the read.</returns>
    public static MessageEntry[] ReadAll(MessageHub hub)
    {
        ArgumentNullException.ThrowIfNull(hub);
        MessageView view = hub.View();
        MessageEntry[] rows = new MessageEntry[checked((int)view.Count)];
        int read = view.Read(0, rows);
        return rows[..read];
    }
}

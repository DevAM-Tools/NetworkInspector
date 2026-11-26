// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Protocols.Helpers;

/// <summary>Address family enclosing the current synchronous transport dispatch, also available to a Skip populator.</summary>
internal static class ActiveIpLayer
{
    /// <summary>Set by each IP parser on entry and restored in its finally so nested tunnels keep their own family.</summary>
    [ThreadStatic]
    internal static bool IsIpv6;
}

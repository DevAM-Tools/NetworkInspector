// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Helpers;

/// <summary>
/// Address family of the innermost IP layer whose Parse is on this thread's call stack. Read through
/// <see cref="EnclosingIp"/> during Parse only; a lazy populator or a deferred text must never read it, because it
/// then describes whatever the thread parses at that moment.
/// </summary>
/// <remarks>Thread safety: <see langword="[ThreadStatic]"/>; each parsing thread has its own value.</remarks>
internal static class ActiveIpLayer
{
    /// <summary>Set by each IP parser on entry and restored in its finally so nested tunnels keep their own
    /// family.</summary>
    [ThreadStatic]
    internal static bool IsIpv6;
}

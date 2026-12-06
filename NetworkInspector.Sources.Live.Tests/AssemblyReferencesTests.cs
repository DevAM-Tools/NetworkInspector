// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Tests;

/// <summary>
/// Verifies <c>NetworkInspector.Sources.Live</c> package dependency boundaries and read-only local capture guarantees
/// (zero third-party packages, zero outbound HTTP/socket references, zero packet-injection native exports).
/// </summary>
public sealed class AssemblyReferencesTests
{
    #region Allowed references

    /// <summary>Repository assemblies that <c>NetworkInspector.Sources.Live</c> is permitted to reference.</summary>
    private static readonly HashSet<string> _AllowedInternalReferences = new(StringComparer.Ordinal)
    {
        "NetworkInspector.Core",
        "NetworkInspector.Limits",
        "NetworkInspector.Values",
    };

    /// <summary>Forbidden outbound network assemblies.</summary>
    private static readonly string[] _ForbiddenNetworkAssemblies =
    [
        "System.Net.Http",
        "System.Net.Sockets",
        "System.Net.WebSockets",
    ];

    #endregion

    #region Verification tests

    [Test, Property("Card", "TEST-LIVE-PACKAGE")]
    public async Task LiveAssemblyHasOnlyCoreReferencesNoOutboundNetworkAndNoInjectionSymbols()
    {
        Assembly liveAssembly = typeof(LiveSource).Assembly;
        AssemblyName[] references = liveAssembly.GetReferencedAssemblies();

        List<string> disallowedInternal = [];
        List<string> thirdParty = [];
        List<string> outboundNet = [];

        foreach (AssemblyName reference in references)
        {
            string name = reference.Name ?? string.Empty;
            if (name.StartsWith("NetworkInspector.", StringComparison.Ordinal))
            {
                if (!_AllowedInternalReferences.Contains(name))
                {
                    disallowedInternal.Add(name);
                }
            }
            else if (name.StartsWith("System.", StringComparison.Ordinal) || name is "System" or "netstandard" or "mscorlib")
            {
                foreach (string forbidden in _ForbiddenNetworkAssemblies)
                {
                    if (string.Equals(name, forbidden, StringComparison.OrdinalIgnoreCase))
                    {
                        outboundNet.Add(name);
                    }
                }
            }
            else if (!string.Equals(name, "InvariantStringHelper", StringComparison.Ordinal))
            {
                thirdParty.Add(name);
            }
        }

        await Assert.That(disallowedInternal).IsEmpty();
        await Assert.That(thirdParty).IsEmpty();
        await Assert.That(outboundNet).IsEmpty();

        // Confirm LibPcapNative declares no packet-injection entry points (pcap_sendpacket / pcap_inject).
        MemberInfo[] members = typeof(LibPcapNative).GetMembers(BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static);
        List<string> injectionSymbols = [];
        foreach (MemberInfo member in members)
        {
            if (member.Name.Contains("SendPacket", StringComparison.OrdinalIgnoreCase)
                || member.Name.Contains("Inject", StringComparison.OrdinalIgnoreCase))
            {
                injectionSymbols.Add(member.Name);
            }
        }

        await Assert.That(injectionSymbols).IsEmpty();
    }

    #endregion
}

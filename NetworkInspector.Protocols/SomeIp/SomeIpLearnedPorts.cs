// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.SomeIp;

/// <summary>Endpoint announcements on one capture interface. Only ordered ingestion reads or updates this
/// cache.</summary>
internal sealed class SomeIpLearnedPorts(ReadOnlySpan<ushort> ignore, Limit? limit = null)
{
    internal readonly record struct Endpoint(int Interface, byte Family, IPv6Address Address, ushort Port, int Vlan =
        -1);

    private readonly SomeIpPortSet _Ignore = SomeIpPortSet.Create(ignore);
    private readonly HashSet<Endpoint> _Endpoints = [];
    private readonly Queue<Endpoint> _Order = new();

    internal long Capacity => limit?.Ceiling
        ?? SomeIpLimits.LearnedEndpoints.Default;

    internal long Evictions { get; private set; }

    internal void Learn(Endpoint endpoint)
    {
        if (endpoint.Port == 0 || _Ignore.Contains(endpoint.Port) || !_Endpoints.Add(endpoint))
        {
            return;
        }
        _Order.Enqueue(endpoint);
        if (_Order.Count > Capacity)
        {
            _Endpoints.Remove(_Order.Dequeue());
            Evictions++;
        }
    }

    internal bool Contains(Endpoint endpoint) => _Endpoints.Contains(endpoint);
}

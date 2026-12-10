// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Discovery;

/// <summary>
/// Reads operating-system network adapter metadata from <see cref="NetworkInterface.GetAllNetworkInterfaces"/>.
/// Stateless; thread-safe.
/// </summary>
/// <seealso cref="IOsNetworkInterfaceProvider"/>
internal sealed class SystemOsNetworkInterfaceProvider : IOsNetworkInterfaceProvider
{
    #region Singleton

    /// <summary>Shared stateless instance.</summary>
    internal static SystemOsNetworkInterfaceProvider Instance { get; } = new();

    /// <summary>Prevents external instantiation.</summary>
    private SystemOsNetworkInterfaceProvider()
    {
    }

    #endregion

    #region Enumeration

    /// <inheritdoc/>
    public IReadOnlyList<OsAdapterSnapshot> GetAdapters()
    {
        NetworkInterface[] adapters;
        try
        {
            adapters = NetworkInterface.GetAllNetworkInterfaces();
        }
        catch (NetworkInformationException)
        {
            // Sandboxed environments may restrict OS interface tables; fall back cleanly to pcap_findalldevs alone.
            return [];
        }

        if (adapters.Length == 0)
        {
            return [];
        }

        List<OsAdapterSnapshot> result = new(adapters.Length);
        for (int i = 0; i < adapters.Length; i++)
        {
            NetworkInterface nic = adapters[i];
            MacAddress? mac = _TryReadMacAddress(nic);
            List<string> addresses = _ReadUnicastAddresses(nic);
            ulong? speed = nic.Speed > 0
                ? (ulong)nic.Speed
                : null;

            result.Add(new OsAdapterSnapshot(
                nic.Id ?? string.Empty,
                nic.Name ?? string.Empty,
                nic.Description,
                mac,
                addresses,
                nic.NetworkInterfaceType == NetworkInterfaceType.Loopback,
                nic.OperationalStatus == OperationalStatus.Up,
                speed));
        }

        return result;
    }

    /// <summary>Extracts a 6-byte hardware MAC address when reported by <paramref name="nic"/>.</summary>
    /// <param name="nic">Operating-system network interface.</param>
    /// <returns>The parsed <see cref="MacAddress"/>, or <see langword="null"/> when absent or not 6 bytes.</returns>
    private static MacAddress? _TryReadMacAddress(NetworkInterface nic)
    {
        byte[] bytes = nic.GetPhysicalAddress().GetAddressBytes();
        if (bytes.Length != 6)
        {
            return null;
        }

        return MacAddress.TryFromBytes(bytes, out MacAddress mac)
            ? mac
            : null;
    }

    /// <summary>Reads all unicast IPv4 and IPv6 addresses assigned to <paramref name="nic"/>.</summary>
    /// <param name="nic">Operating-system network interface.</param>
    /// <returns>Formatted address strings, or an empty list when properties are unavailable.</returns>
    private static List<string> _ReadUnicastAddresses(NetworkInterface nic)
    {
        try
        {
            UnicastIPAddressInformationCollection unicast = nic.GetIPProperties().UnicastAddresses;
            if (unicast.Count == 0)
            {
                return [];
            }

            List<string> addresses = new(unicast.Count);
            for (int i = 0; i < unicast.Count; i++)
            {
                IPAddress ip = unicast[i].Address;
                if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && ip.ScopeId != 0)
                {
                    ip = new IPAddress(ip.GetAddressBytes());
                }

                addresses.Add(Invariant($"{ip}"));
            }

            return addresses;
        }
        catch (NetworkInformationException)
        {
            return [];
        }
        catch (PlatformNotSupportedException)
        {
            return [];
        }
    }

    #endregion
}

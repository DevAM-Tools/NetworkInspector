// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using System;
using NetworkInspector.Licensing;

namespace Ni.Fixture;

/// <summary>An application that prints its own embedded license inventory, one line per entry.</summary>
internal static class Program
{
    /// <summary>
    /// Reads the inventory embedded by the build and prints <c>{kind} {name} {version} {license} {holder}</c> per
    /// entry.
    /// </summary>
    /// <returns>0 when the inventory was read, 1 otherwise.</returns>
    private static int Main()
    {
        if (!LicenseInventory.TryReadEmbedded(
            typeof(Program).Assembly,
            16L << 20,
            out LicenseInventory? inventory,
            out string? problem))
        {
            Console.Error.WriteLine(problem);
            return 1;
        }

        foreach (LicenseEntry entry in inventory.Entries)
        {
            Console.WriteLine(string.Join(' ', entry.Kind, entry.Name, entry.Version, entry.License, entry.Holder));
        }

        return 0;
    }
}

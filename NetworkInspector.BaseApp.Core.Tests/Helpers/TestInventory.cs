// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Helpers;

/// <summary>A small valid application license inventory for compositions in tests.</summary>
internal static class TestInventory
{
    /// <summary>The inventory: the application and one component.</summary>
    internal static LicenseInventory Value { get; } = new([
        new LicenseEntry(LicenseEntryKind.Application, "Test.Application", "1.0.0", "MIT", "Test Holder", "MIT License text of the test application.",
            null, null),
        new LicenseEntry(LicenseEntryKind.Component, "Test.Component", "2.1.0", "Apache-2.0", "Component Holder", "Apache License text of the component.",
            "https://example.org/component", "Test.Application"),
    ]);

    /// <summary>A new stream of the inventory as the embedded resource holds it.</summary>
    /// <returns>The stream, at position 0.</returns>
    internal static Stream Stream()
    {
        MemoryStream stream = new();
        Value.Write(stream);
        stream.Position = 0;
        return stream;
    }

    /// <summary>Gives a builder the test inventory as its embedded resource.</summary>
    /// <param name="builder">The builder.</param>
    /// <returns>The builder.</returns>
    internal static CoreBuilder WithTestInventory(this CoreBuilder builder)
    {
        builder.ApplicationInventory = Stream;
        return builder;
    }
}

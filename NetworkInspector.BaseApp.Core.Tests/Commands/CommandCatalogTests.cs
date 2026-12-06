// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>The command catalog: search and schemas.</summary>
internal sealed class CommandCatalogTests
{
    /// <summary>A frozen registry with the base fixture commands.</summary>
    /// <returns>The catalog.</returns>
    private static CommandCatalog _Catalog()
    {
        CommandRegistry registry = new();
        new TestCommands().RegisterBase(registry);
        _ = registry.TryFreeze(out _);
        return registry.Catalog;
    }

    [Test]
    public async Task SearchScoresNameAboveDescription()
    {
        CommandCatalog catalog = _Catalog();

        IReadOnlyList<CommandDescriptor> hits = catalog.Search("counter add", 10);

        await Assert.That(hits[0].Name).IsEqualTo("sample.counter.add");
        await Assert.That(hits.Select(static hit => hit.Name)).Contains("sample.counter.read");
        await Assert.That(hits.Any(static hit => hit.Name == "test.app.login")).IsFalse();
        await Assert.That(catalog.Search("counter", 1).Count).IsEqualTo(1);
    }

    [Test]
    public async Task EmptySearchListsAll()
    {
        CommandCatalog catalog = _Catalog();

        IReadOnlyList<CommandDescriptor> all = catalog.Search("  ", 100);

        await Assert.That(all.Select(static descriptor => descriptor.Name).ToArray()).IsEquivalentTo(
            catalog.All.Select(static descriptor => descriptor.Name).ToArray(), CollectionOrdering.Matching);
        await Assert.That(catalog.All.Select(static descriptor => descriptor.Name).ToArray())
            .IsEquivalentTo(catalog.All.Select(static descriptor => descriptor.Name).Order(StringComparer.Ordinal)
                .ToArray(), CollectionOrdering.Matching);
        await Assert.That(catalog.TryGet("nope.none", out _)).IsFalse();
    }

    [Test]
    public async Task SchemaHasNoAdditionalProperties()
    {
        CommandCatalog catalog = _Catalog();

        CommandDescriptor add = catalog.All.Single(static descriptor => descriptor.Name == "sample.counter.add");
        using JsonDocument schema = JsonDocument.Parse(add.ParametersSchemaJson);

        await Assert.That(schema.RootElement.GetProperty("additionalProperties").GetBoolean()).IsFalse();
        await Assert.That(schema.RootElement.GetProperty("properties").TryGetProperty("amount", out _)).IsTrue();
        await Assert.That(add.ResultSchemaJson).Contains("\"value\"");
        await Assert.That(add.FromPlugin).IsFalse();
        await Assert.That(add.Examples.Single().Title).IsEqualTo("Add one");
    }
}

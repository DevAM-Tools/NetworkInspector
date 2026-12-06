// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>The OpenAPI writer: query parameters exactly where they apply, and the cache per catalog.</summary>
public sealed class OpenApiDocumentWriterTests
{
    /// <summary>A descriptor with the given options.</summary>
    /// <param name="name">The command name.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="targetKind">The target kind, or null.</param>
    /// <param name="dryRun">Whether it takes dryRun.</param>
    /// <returns>The descriptor.</returns>
    private static CommandDescriptor _Descriptor(string name, CommandKind kind, string? targetKind, bool dryRun) =>
        new(name, "A test command.", kind, targetKind, false, "{\"type\":\"object\",\"properties\":{}}", "{\"type\":\"object\"}", [], "test", false,
            dryRun);

    /// <summary>The query parameter names of the POST operation of one command.</summary>
    /// <param name="document">The document.</param>
    /// <param name="name">The command.</param>
    /// <returns>The names.</returns>
    private static string[] _Parameters(JsonElement document, string name) =>
        [.. document.GetProperty("paths").GetProperty(Invariant($"/api/commands/{name}")).GetProperty("post").GetProperty("parameters")
            .EnumerateArray().Select(static parameter => parameter.GetProperty("name").GetString()!)];

    [Test]
    public async Task TargetDryRunAndConfirmAppearExactlyWhenTheyApply()
    {
        CommandCatalog catalog = new([
            _Descriptor("t.read", CommandKind.Read, null, false),
            _Descriptor("t.targeted", CommandKind.Change, "counter", false),
            _Descriptor("t.preview", CommandKind.Change, null, true),
            _Descriptor("t.purge", CommandKind.Destructive, null, true),
        ]);
        ApplicationIdentity identity = new("Test.App", "Test App", "TestApp", "1.2.3");

        using JsonDocument document = JsonDocument.Parse(OpenApiDocumentWriter.Build(catalog, identity));
        JsonElement root = document.RootElement;

        await Assert.That(_Parameters(root, "t.read")).IsEmpty();
        await Assert.That(_Parameters(root, "t.targeted")).IsEquivalentTo(["target"], CollectionOrdering.Matching);
        await Assert.That(_Parameters(root, "t.preview")).IsEquivalentTo(["dryRun"], CollectionOrdering.Matching);
        await Assert.That(_Parameters(root, "t.purge")).IsEquivalentTo(["dryRun", "confirm"], CollectionOrdering.Matching);
        await Assert.That(root.GetProperty("info").GetProperty("version").GetString()).IsEqualTo("1.2.3");
        await Assert.That(OpenApiStructure.Check(root)).IsEmpty();
    }

    [Test]
    [Category("Slow")] // Slow by design: starts the web host in process.
    public async Task CacheKeepsBytesPerCatalogAndRebuildsAfterARepublish()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: RestArguments.WithAgentPlugin);
        OpenApiDocumentCache cache = sample.App.Services.GetRequiredService<OpenApiDocumentCache>();

        byte[] first = cache.Current();
        byte[] again = cache.Current();
        await sample.AcceptLicensesAsync();
        byte[] afterPlugins = cache.Current();

        await Assert.That(ReferenceEquals(first, again)).IsTrue();
        await Assert.That(ReferenceEquals(first, afterPlugins)).IsFalse();
        await Assert.That(Encoding.UTF8.GetString(afterPlugins)).Contains("test.cancel.self");
        await Assert.That(Encoding.UTF8.GetString(first)).DoesNotContain("test.cancel.self");
    }
}

/// <summary>The headers of every /api/ answer, also the ones the framework writes.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class ApiHeadersMiddlewareTests
{
    [Test]
    public async Task UnknownApiPathHasNoStoreAndOtherPathsAreUntouched()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();

        RawAnswer unknown = await sample.SendAsync(HttpMethod.Get, "/api/x");
        RawAnswer outside = await sample.SendAsync(HttpMethod.Get, "/not-api.txt");

        await Assert.That(unknown.Status).IsEqualTo(404);
        await RestSurfaceTests.NoStoreNoCorsAsync(unknown);
        await Assert.That(outside.Headers.TryGetValue("Cache-Control", out string? cache) ? cache : string.Empty).IsNotEqualTo("no-store");
    }
}

/// <summary>The query checks of <c>GET /api/commands</c> and the error body against its published schema.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class RestQueryTests
{
    [Test]
    public async Task MaxRefusalsAndARepeatedKey()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        await sample.SetSettingAsync("agent.pageRows", "50");

        RawAnswer longSearch = await sample.SendAsync(HttpMethod.Get, "/api/commands?search=" + new string('a', 201));
        using (JsonDocument longBody = longSearch.Json())
        {
            await Assert.That(longSearch.Status).IsEqualTo(400);
            await Assert.That(longBody.RootElement.GetProperty("error").GetProperty("parameter").GetString()).IsEqualTo("search");
        }

        foreach (string query in (string[])["max=0", "max=-1", "max=10x", "max=51", "max=1&max=2"])
        {
            RawAnswer answer = await sample.SendAsync(HttpMethod.Get, "/api/commands?" + query);
            using JsonDocument body = answer.Json();
            await Assert.That(answer.Status).IsEqualTo(400).Because(query);
            await Assert.That(body.RootElement.GetProperty("error").GetProperty("parameter").GetString()).IsEqualTo("max");
        }

        RawAnswer repeated = await sample.SendAsync(HttpMethod.Get, "/api/commands?search=a&search=b");
        RawAnswer fifty = await sample.SendAsync(HttpMethod.Get, "/api/commands?max=50&search=settings");
        using JsonDocument repeatedBody = repeated.Json();
        using JsonDocument fiftyBody = fifty.Json();

        await Assert.That(repeated.Status).IsEqualTo(400);
        await Assert.That(repeatedBody.RootElement.GetProperty("error").GetProperty("parameter").GetString()).IsEqualTo("search");
        await Assert.That(fifty.Status).IsEqualTo(200);
        await Assert.That(fiftyBody.RootElement.GetProperty("result").GetProperty("commands").GetArrayLength()).IsGreaterThan(0);
    }

    [Test]
    public async Task ErrorBodyMatchesTheExportedSchema()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        using JsonDocument document = (await sample.SendAsync(HttpMethod.Get, "/api/openapi.json")).Json();
        RawAnswer error = await sample.SendAsync(HttpMethod.Post, "/api/commands/no.such.command", "{}");
        using JsonDocument body = error.Json();

        // The published schema names exactly the members the hand-written error path writes.
        JsonElement schema = document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("Error");
        string[] top = [.. schema.GetProperty("properties").EnumerateObject().Select(static member => member.Name).Order(
            StringComparer.Ordinal)];
        string[] inner = [.. schema.GetProperty("properties").GetProperty("error").GetProperty("properties").EnumerateObject()
            .Select(static member => member.Name).Order(StringComparer.Ordinal)];

        await Assert.That(top).IsEquivalentTo(body.RootElement.EnumerateObject().Select(static member => member.Name)
            .Order(StringComparer.Ordinal).ToArray(),
            CollectionOrdering.Matching);
        await Assert.That(inner).IsEquivalentTo(body.RootElement.GetProperty("error").EnumerateObject().Select(
            static member => member.Name)
            .Order(StringComparer.Ordinal).ToArray(), CollectionOrdering.Matching);
    }
}

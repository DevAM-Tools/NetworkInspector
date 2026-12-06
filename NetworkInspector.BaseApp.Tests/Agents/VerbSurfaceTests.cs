// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>One declaration and one pipeline behind REST, MCP, the command line, and the shell.</summary>
[Category("Slow")] // Slow by design: starts the web host in process and command-line calls as processes.
[NotInParallel]
public sealed class OneDefinitionTests
{
    [Test]
    [Property("Card", "TEST-CMD-ONE-DEFINITION")]
    public async Task RestMcpAndHelpShowTheSameSchemaAndExample()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        await using McpClient mcp = await McpHttp.ConnectAsync(sample);

        using JsonDocument rest = (await sample.SendAsync(HttpMethod.Get, "/api/commands/sample.counter.add")).Json();
        using JsonDocument search = JsonDocument.Parse(McpHttp.Json(await mcp.CallToolAsync("search_commands",
            new Dictionary<string, object?> { ["text"] = "counter" })));
        using JsonDocument described = JsonDocument.Parse(McpHttp.Json(await mcp.CallToolAsync("describe_command",
            new Dictionary<string, object?> { ["name"] = "sample.counter.add" })));
        ProcessResult help = await RunningSample.RunToEndAsync(sample.SettingsPath, null, [], "help", "sample.counter.add");

        JsonElement fromRest = rest.RootElement.GetProperty("result");
        foreach (JsonElement descriptor in (JsonElement[])[fromRest, described.RootElement])
        {
            using JsonDocument schema = JsonDocument.Parse(descriptor.GetProperty("parametersSchemaJson").GetString()!);
            await Assert.That(descriptor.GetProperty("name").GetString()).IsEqualTo("sample.counter.add");
            await Assert.That(descriptor.GetProperty("description").GetString()).IsEqualTo(fromRest.GetProperty("description").GetString());
            await Assert.That(schema.RootElement.GetProperty("properties").EnumerateObject().Select(static member => member.Name)
                .ToArray())
                .IsEquivalentTo(["amount"], CollectionOrdering.Matching);
            await Assert.That(schema.RootElement.GetProperty("properties").GetProperty("amount").GetProperty("type").ToString()).Contains(
                "integer");
            await Assert.That(schema.RootElement.GetProperty("required").EnumerateArray().Select(static item => item
                .GetString()!).ToArray())
                .IsEquivalentTo(["amount"], CollectionOrdering.Matching);
        }

        await Assert.That(search.RootElement.GetProperty("commands").EnumerateArray().Select(static command => command
            .GetProperty("name").GetString())
            .ToArray()).Contains("sample.counter.add");
        await Assert.That(help.ExitCode).IsEqualTo(0).Because(help.Error);
        await Assert.That(help.Output).Contains(fromRest.GetProperty("description").GetString()!);
        await Assert.That(help.Output).Contains("amount  integer  required");
        await Assert.That(help.Output).Contains("Add two");
        await Assert.That(help.Output).Contains("run sample.counter.add --param amount=2");
    }

    [Test]
    [Property("Card", "TEST-CMD-ONE-PIPELINE")]
    public async Task SameInvalidCallFromFourOriginsGivesOneSentenceAndFourLogEntries()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        await using McpClient mcp = await McpHttp.ConnectAsync(sample);
        long before = sample.Composition.Commands.Log.Read().Select(static entry => entry.Sequence).DefaultIfEmpty(0)
            .Max();

        using JsonDocument rest = (await sample.SendAsync(HttpMethod.Post, "/api/commands/sample.counter.add", "{\"amount\":\"x\"}")).Json();
        using JsonDocument overMcp = JsonDocument.Parse(McpHttp.Json(await McpHttp.RunAsync(mcp, "sample.counter.add", "{\"amount\":\"x\"}")));
        ProcessResult cli = await RunningSample.RunToEndAsync(sample.SettingsPath, null, [], "run", "sample.counter.add", "--param", "amount=x");
        JsonCommandAnswer ui = await sample.Composition.Commands.RunJsonAsync("sample.counter.add", "{\"amount\":\"x\"}"u8.ToArray(), CommandOrigin.Ui,
            new(), CancellationToken.None);
        string sentence = rest.RootElement.GetProperty("error").GetProperty("message").GetString()!;
        CommandLogEntry[] entries = [.. sample.Composition.Commands.Log.Read()
            .Where(entry => entry.Sequence > before && entry.Name == "sample.counter.add")];

        await Assert.That(rest.RootElement.GetProperty("error").GetProperty("parameter").GetString()).IsEqualTo("amount");
        await Assert.That(overMcp.RootElement.GetProperty("error").GetProperty("message").GetString()).IsEqualTo(sentence);
        await Assert.That(cli.ExitCode).IsEqualTo(1);
        await Assert.That(cli.Error).Contains("InvalidParameters: " + sentence + " (parameter amount)");
        await Assert.That(ui.Error!.Value.Message).IsEqualTo(sentence);
        await Assert.That(entries.Select(static entry => entry.Origin).Order().ToArray())
            .IsEquivalentTo([CommandOrigin.Ui, CommandOrigin.Cli, CommandOrigin.Rest, CommandOrigin.Mcp],
                CollectionOrdering.Any);
        await Assert.That(entries.Length).IsEqualTo(4);
    }
}

/// <summary>The license gate and its acceptance on every surface.</summary>
[Category("Slow")] // Slow by design: starts the web host in process and command-line calls as processes.
[NotInParallel]
public sealed class LicenseSurfaceTests
{
    [Test]
    [Property("Card", "TEST-LICENSE-GATE")]
    public async Task ReadsBeforeAcceptanceAndRefusalsOnRestAndCli()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();

        RawAnswer messages = await sample.SendAsync(HttpMethod.Post, "/api/commands/messages.list", "{}");
        ProcessResult cli = await RunningSample.RunToEndAsync(sample.SettingsPath, null, [], "run", "messages.list", "--attach");
        RawAnswer licenses = await sample.SendAsync(HttpMethod.Post, "/api/commands/license.read", "{}");
        RawAnswer settings = await sample.SendAsync(HttpMethod.Post, "/api/commands/settings.read", "{\"group\":\"plugins\"}");

        await Assert.That(messages.Status).IsEqualTo(403);
        await Assert.That(messages.Body).Contains("LicenseNotAccepted");
        await Assert.That(cli.ExitCode).IsEqualTo(1);
        await Assert.That(cli.Error).Contains("LicenseNotAccepted");
        await Assert.That(licenses.Status).IsEqualTo(200);
        await Assert.That(settings.Status).IsEqualTo(200);
    }

    [Test]
    [Property("Card", "TEST-LICENSE-AGENT-ACCEPT")]
    public async Task AcceptNeedsTheCurrentHashOnEverySurface()
    {
        // The hash of the inventory without a plugin of plugins.paths, read before one is added (the sample's own
        // plugin is in both).
        await using InProcessSample plain = await InProcessSample.StartAsync();
        using JsonDocument read = (await plain.SendAsync(HttpMethod.Post, "/api/commands/license.read", "{}")).Json();
        string oldHash = read.RootElement.GetProperty("result").GetProperty("hash").GetString()!;
        RawAnswer accepted = await plain.SendAsync(HttpMethod.Post, "/api/commands/license.accept", Invariant($"{{\"hash\":\"{oldHash}\"}}"));

        // A second agent accepts the old hash where the plugin is part of the inventory: refused naming both hashes.
        await using InProcessSample withPlugin = await InProcessSample.StartAsync(arguments:
            ["--set", TestPluginFolders.PathsOverride(TestPluginFolders.Of("LicenseVariantA"))]);
        await using McpClient mcp = await McpHttp.ConnectAsync(withPlugin);
        CallToolResult outdated = await mcp.CallToolAsync("accept_licenses", new Dictionary<string, object?> { ["hash"] = oldHash });
        using JsonDocument outdatedBody = JsonDocument.Parse(McpHttp.Json(outdated));
        string message = outdatedBody.RootElement.GetProperty("error").GetProperty("message").GetString()!;

        // Fresh folders: the command line accepts; a start with --accept-licenses opens accepted without a popup.
        using TempFolder freshCli = new();
        ProcessResult cli = await RunningSample.RunToEndAsync(freshCli.Path, null, [], "license", "accept", oldHash);
        await using InProcessSample started = await InProcessSample.StartAsync(arguments: ["--accept-licenses", oldHash]);
        using JsonDocument state = (await started.SendAsync(HttpMethod.Post, "/api/commands/ui.state", "{}")).Json();

        await Assert.That(accepted.Status).IsEqualTo(200);
        await Assert.That(outdated.IsError == true).IsTrue();
        await Assert.That(outdatedBody.RootElement.GetProperty("error").GetProperty("code").GetString()).IsEqualTo("InvalidState");
        await Assert.That(message).Contains(LicenseHash.Short(oldHash));
        await Assert.That(message).Contains(LicenseHash.Short(withPlugin.Composition.Licenses.Hash));
        await Assert.That(cli.ExitCode).IsEqualTo(0).Because(cli.Error);
        await Assert.That(cli.Output).Contains("Accepted");
        await Assert.That(started.Composition.Licenses.State).IsEqualTo(LicenseGateState.Accepted);
        await Assert.That(state.RootElement.GetProperty("result").GetProperty("parts").GetProperty("ui.popups").GetProperty("value").GetProperty(
            "stack")
            .GetArrayLength()).IsEqualTo(0);
    }
}

/// <summary>A refused setting gives one sentence on REST and the command line and changes nothing.</summary>
[Category("Slow")] // Slow by design: starts the web host in process and a command-line call as a process.
public sealed class SettingsProblemTests
{
    [Test]
    [Property("Card", "TEST-SETTINGS-PROBLEMS")]
    public async Task UnknownKeySentenceIsEqualOnRestAndCliAndNothingChanges()
    {
        const string Sentence = "Unknown setting sample.greting. Did you mean sample.greeting?";
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        SortedDictionary<string, string> before = _SettingsFiles(sample.SettingsPath);

        RawAnswer rest = await sample.SendAsync(HttpMethod.Post, "/api/commands/settings.set",
            "{\"scope\":\"application\",\"key\":\"sample.greting\",\"value\":\"Hi\"}");
        using JsonDocument restBody = rest.Json();
        ProcessResult cli = await RunningSample.RunToEndAsync(sample.SettingsPath, null, [], "run", "settings.set", "--param", "scope=application",
            "--param", "key=sample.greting", "--param", "value=Hi");
        using JsonDocument read = (await sample.SendAsync(HttpMethod.Post, "/api/commands/settings.read", "{\"scope\":\"application\"}")).Json();

        await Assert.That(rest.Status).IsEqualTo(400);
        await Assert.That(restBody.RootElement.GetProperty("error").GetProperty("message").GetString()).IsEqualTo(Sentence);
        await Assert.That(cli.ExitCode).IsEqualTo(1);
        await Assert.That(cli.Error).Contains("InvalidParameters: " + Sentence);
        await Assert.That(read.RootElement.GetProperty("result").GetProperty("rows").EnumerateArray()
            .All(static row => row.GetProperty("pendingText").ValueKind == JsonValueKind.Null)).IsTrue();
        await Assert.That(_SettingsFiles(sample.SettingsPath)).IsEquivalentTo(before);
    }

    /// <summary>The settings files of a folder (logs and records left out: they change with every request).</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>Path → content.</returns>
    private static SortedDictionary<string, string> _SettingsFiles(string folder)
    {
        SortedDictionary<string, string> files = new(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(folder, path);
            if (relative.StartsWith("logs", StringComparison.Ordinal) || relative.StartsWith("journal", StringComparison.Ordinal))
            {
                continue;
            }

            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using StreamReader reader = new(stream);
            files[relative] = reader.ReadToEnd();
        }

        return files;
    }
}

/// <summary>The command-line label and the token read of an attached call, in process.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
[NotInParallel]
public sealed class ClientLabelTests
{
    [Test]
    public async Task LabelRunsAsCliOnlyWhenExactAndPassesTheGateLikeAnyRequest()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        (string Value, CommandOrigin Origin)[] cases = [("cli", CommandOrigin.Cli), ("CLI", CommandOrigin.Rest), ("none",
            CommandOrigin.Rest)];
        foreach ((string value, CommandOrigin origin) in cases)
        {
            long before = sample.Composition.Commands.Log.Read().Select(static entry => entry.Sequence).DefaultIfEmpty(
                0).Max();
            _ = await sample.SendAsync(HttpMethod.Post, "/api/commands/app.status", "{}", request =>
            {
                if (value != "none")
                {
                    request.Headers.Add("X-Ni-Client", value);
                }
            });
            CommandLogEntry entry = sample.Composition.Commands.Log.Read().First(item => item.Sequence > before && item
                .Name == "app.status");
            await Assert.That(entry.Origin).IsEqualTo(origin).Because(value);
        }

        long last = sample.Composition.Commands.Log.Read().Max(static entry => entry.Sequence);
        _ = await sample.SendAsync(HttpMethod.Post, "/api/commands/app.status", "{}", static request =>
        {
            request.Headers.Add("X-Ni-Client", "cli");
            request.Headers.Add("X-Ni-Client", "cli");
        });
        await Assert.That(sample.Composition.Commands.Log.Read().First(item => item.Sequence > last).Origin).IsEqualTo(
            CommandOrigin.Rest);
    }

    [Test]
    public async Task TokenOnNeedsTheTokenEvenWithTheLabel()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: ["--set", "access.requireToken=true"]);

        RawAnswer labelled = await sample.SendAsync(HttpMethod.Get, "/api/status", null, static request => request.Headers.Add("X-Ni-Client",
            "cli"));

        await Assert.That(labelled.Status).IsEqualTo(401);
    }

    [Test]
    public async Task WithoutTokenStdinStandardInputIsNeverReadAndBothRefusalsHaveTheirSentence()
    {
        await using InProcessSample open = await InProcessSample.StartAsync();
        ProcessResult unread = await InProcessVerb.RunAsync(open.SettingsPath, new ThrowingReader(), "run", "app.status", "--attach", "--json");

        await using InProcessSample guarded = await InProcessSample.StartAsync(arguments: ["--set", "access.requireToken=true"]);
        string token = guarded.PrintedToken()!;
        ProcessResult required = await InProcessVerb.RunAsync(guarded.SettingsPath, new ThrowingReader(), "run", "app.status", "--attach");
        ProcessResult rejected = await InProcessVerb.RunAsync(guarded.SettingsPath, new StringReader("wrong\n"), "run", "app.status", "--attach",
            "--token-stdin");
        ProcessResult passed = await InProcessVerb.RunAsync(guarded.SettingsPath, new StringReader(token + "\n"), "run", "app.status",
            "--attach",
            "--token-stdin", "--json");

        await Assert.That(unread.ExitCode).IsEqualTo(0).Because(unread.Error);
        await Assert.That(required.ExitCode).IsEqualTo(1);
        await Assert.That(required.Error.Trim()).IsEqualTo(VerbRunner.TokenRequiredSentence);
        await Assert.That(required.Output).IsEmpty();
        await Assert.That(rejected.Error.Trim()).IsEqualTo("The access token was not accepted.");
        await Assert.That(passed.ExitCode).IsEqualTo(0).Because(passed.Error);
        await Assert.That(passed.Output + passed.Error).DoesNotContain(token);
    }
}

/// <summary>The worked calls of docs/agents.md, each the body of one test (in-process host with the token
/// on).</summary>
/// <remarks>
/// Sync: docs/agents.md § Worked calls. No test reads the Markdown file; the document shows these bodies.
/// </remarks>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class AgentDocumentTests
{
    /// <summary>Starts the sample with the token on and accepted licenses; the token is the one printed at
    /// start.</summary>
    /// <returns>The sample, its token set for every call.</returns>
    private static async Task<InProcessSample> _StartAsync()
    {
        InProcessSample sample = await InProcessSample.StartAsync(arguments: ["--set", "access.requireToken=true"]);
        sample.Token = sample.PrintedToken();
        await sample.AcceptLicensesAsync();
        return sample;
    }

    [Test]
    [Property("Card", "TEST-DOC-AGENTS")]
    public async Task ConnectWithTokenListsSixTools()
    {
        await using InProcessSample sample = await _StartAsync();
        await using McpClient client = await McpHttp.ConnectAsync(sample);

        IList<McpClientTool> tools = await client.ListToolsAsync();

        await Assert.That(tools.Count).IsEqualTo(6);
    }

    [Test]
    [Property("Card", "TEST-DOC-AGENTS")]
    public async Task SearchFindsTheCounterCommand()
    {
        await using InProcessSample sample = await _StartAsync();
        await using McpClient client = await McpHttp.ConnectAsync(sample);

        CallToolResult found = await client.CallToolAsync("search_commands", new Dictionary<string, object?> { ["text"] = "counter", ["max"] = 5 });

        await Assert.That(McpHttp.Json(found)).Contains("\"name\":\"sample.counter.add\"");
    }

    [Test]
    [Property("Card", "TEST-DOC-AGENTS")]
    public async Task DescribeShowsAmountAsRequiredInteger()
    {
        await using InProcessSample sample = await _StartAsync();
        await using McpClient client = await McpHttp.ConnectAsync(sample);

        CallToolResult described = await client.CallToolAsync("describe_command", new Dictionary<string, object?> { ["name"] = "sample.counter.add" });
        using JsonDocument descriptor = JsonDocument.Parse(McpHttp.Json(described));
        using JsonDocument schema = JsonDocument.Parse(descriptor.RootElement.GetProperty("parametersSchemaJson").GetString()!);

        await Assert.That(schema.RootElement.GetProperty("required")[0].GetString()).IsEqualTo("amount");
    }

    [Test]
    [Property("Card", "TEST-DOC-AGENTS")]
    public async Task RunStatusAnswersTheIdentity()
    {
        await using InProcessSample sample = await _StartAsync();
        await using McpClient client = await McpHttp.ConnectAsync(sample);

        CallToolResult status = await McpHttp.RunAsync(client, "app.status");

        await Assert.That(McpHttp.Json(status)).Contains("\"name\":\"Sample.Application\"");
    }

    [Test]
    [Property("Card", "TEST-DOC-AGENTS")]
    public async Task UnknownParameterAnswersInvalidParameters()
    {
        await using InProcessSample sample = await _StartAsync();
        await using McpClient client = await McpHttp.ConnectAsync(sample);

        CallToolResult refused = await McpHttp.RunAsync(client, "sample.counter.add", "{\"amount\":1,\"colour\":\"x\"}");

        await Assert.That(refused.IsError == true).IsTrue();
        await Assert.That(McpHttp.Json(refused)).Contains("\"parameter\":\"colour\"");
    }

    [Test]
    [Property("Card", "TEST-DOC-AGENTS")]
    public async Task ReadLicensesShowsTheHash()
    {
        await using InProcessSample sample = await _StartAsync();
        await using McpClient client = await McpHttp.ConnectAsync(sample);

        CallToolResult licenses = await client.CallToolAsync("read_licenses", new Dictionary<string, object?>());

        await Assert.That(McpHttp.Json(licenses)).Contains(Invariant($"\"hash\":\"{sample.Composition.Licenses.Hash}\""));
    }

    [Test]
    [Property("Card", "TEST-DOC-AGENTS")]
    public async Task RestStatusMatchesMcp()
    {
        await using InProcessSample sample = await _StartAsync();
        await using McpClient client = await McpHttp.ConnectAsync(sample);

        RawAnswer rest = await sample.SendAsync(HttpMethod.Post, "/api/commands/app.status", "{}");
        CallToolResult overMcp = await client.CallToolAsync("read_status");
        using JsonDocument restBody = rest.Json();

        await Assert.That(rest.Status).IsEqualTo(200);
        await Assert.That(restBody.RootElement.GetProperty("result").GetProperty("name").GetString())
            .IsEqualTo(JsonDocument.Parse(McpHttp.Json(overMcp)).RootElement.GetProperty("name").GetString());
    }

    [Test]
    [Property("Card", "TEST-DOC-AGENTS")]
    public async Task CommandLineStatusExitsZero()
    {
        await using InProcessSample sample = await _StartAsync();

        ProcessResult status = await InProcessVerb.RunAsync(sample.SettingsPath, new StringReader(sample.Token + "\n"),
            "run", "app.status", "--json",
            "--token-stdin");

        await Assert.That(status.ExitCode).IsEqualTo(0).Because(status.Error);
        await Assert.That(status.Output).Contains("\"name\":\"Sample.Application\"");
    }
}

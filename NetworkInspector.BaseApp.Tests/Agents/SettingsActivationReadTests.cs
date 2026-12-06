// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>An agent reads when a setting takes effect: <c>settings.read</c> over REST, MCP, and the command line names
/// the same
/// activation of each row.</summary>
/// <remarks>Host effect: Contained. The sample runs in the test process on a loopback port the system picks; the
/// command line runs in
/// process (<see cref="InProcessVerb"/>) and attaches to it.</remarks>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class SettingsActivationReadTests
{
    /// <summary>The activation of the first row of a <c>settings.read</c> result, or null when the row has
    /// none.</summary>
    /// <param name="result">The result object.</param>
    /// <returns>The activation text, for example <c>restart</c>.</returns>
    private static string? _Activation(JsonElement result) => result.GetProperty("rows")[0].TryGetProperty("activation",
        out JsonElement activation)
        ? activation.GetString()
        : null;

    [Test, Property("Card", "TEST-SETTINGS-ACTIVATION-READ")]
    public async Task RestMcpAndCommandLineNameTheActivation()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        await using McpClient mcp = await McpHttp.ConnectAsync(sample);
        (string Scope, string Key, string Expected)[] cases =
        [
            ("application", "plugins.paths", "restart"),
            ("counter:1", "sample.counter.resetValue", "reset"),
            ("profile", "ui.theme", "immediate"),
        ];
        List<string> findings = [];

        foreach ((string scope, string key, string expected) in cases)
        {
            string parameters = JsonSerializer.Serialize(new { scope, key });
            using JsonDocument rest = (await sample.SendAsync(HttpMethod.Post, "/api/commands/settings.read", parameters)).Json();
            using JsonDocument overMcp = JsonDocument.Parse(McpHttp.Json(await McpHttp.RunAsync(mcp, "settings.read", parameters)));
            ProcessResult cli = await InProcessVerb.RunAsync(sample.SettingsPath, null, "run", "settings.read", "--param", "scope=" + scope,
                "--param", "key=" + key, "--attach", "--json");
            if (cli.ExitCode != 0)
            {
                findings.Add(Invariant($"{key} command line: exit {cli.ExitCode}: {cli.Error}"));
                continue;
            }

            using JsonDocument overCli = JsonDocument.Parse(cli.Output);
            foreach ((string surface, string? activation) in ((string, string?)[])[("REST", _Activation(rest.RootElement
                .GetProperty("result"))),
                ("MCP", _Activation(overMcp.RootElement)), ("command line", _Activation(overCli.RootElement))])
            {
                if (activation != expected)
                {
                    findings.Add(Invariant($"{key} over {surface}: '{activation}', expected '{expected}'"));
                }
            }
        }

        await Assert.That(findings).IsEmpty().Because(string.Join(Environment.NewLine, findings));
    }
}

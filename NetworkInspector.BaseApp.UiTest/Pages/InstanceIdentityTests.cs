// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using CallToolResult = ModelContextProtocol.Protocol.CallToolResult;
using CoreComposition = NetworkInspector.BaseApp.Core.CoreComposition;
using HttpClientTransport = ModelContextProtocol.Client.HttpClientTransport;
using HttpClientTransportOptions = ModelContextProtocol.Client.HttpClientTransportOptions;
using HttpTransportMode = ModelContextProtocol.Client.HttpTransportMode;
using Implementation = ModelContextProtocol.Protocol.Implementation;
using McpClient = ModelContextProtocol.Client.McpClient;
using McpClientOptions = ModelContextProtocol.Client.McpClientOptions;
using TargetInstanceId = NetworkInspector.BaseApp.Core.Commands.TargetInstanceId;

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The face of an instance: the sample's counter 1 carries a display name and a palette color, an agent reads
/// and changes
/// both, and every open window follows without a reload.</summary>
/// <remarks>Host effect: contained. The sample runs in this process on a loopback port; the browser is
/// headless.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class InstanceIdentityTests : JourneyTest
{
    #region Helpers

    /// <summary>Starts the sample with accepted licenses and hands out its composition.</summary>
    /// <returns>The sample and its composition.</returns>
    private static async Task<(UiSample Sample, CoreComposition Core)> _StartAsync()
    {
        TaskCompletionSource<CoreComposition> composed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        UiSample sample = await UiSample.StartAsync(builder => builder.Core.Composed += composition => composed
            .TrySetResult(composition));
        await sample.AcceptLicensesAsync();
        return (sample, await composed.Task.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    /// <summary>Connects an MCP client to <c>/mcp</c> of the sample.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The client; the caller disposes it.</returns>
    private static async Task<McpClient> _ConnectAsync(UiSample sample)
    {
        Dictionary<string, string> headers = new(StringComparer.Ordinal);
        if (sample.Token is { } token)
        {
            headers["Authorization"] = "Bearer " + token;
        }

        HttpClientTransport transport = new(new HttpClientTransportOptions
        {
            Endpoint = new Uri(sample.Root, "mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
            Name = "instance-test",
            AdditionalHeaders = headers,
        });
        return await McpClient.CreateAsync(transport, new McpClientOptions { ClientInfo = new Implementation { Name =
            "instance-test", Version = "1.0" } });
    }

    /// <summary>Runs one command through the MCP tool <c>run_command</c>; throws with the answer when it
    /// failed.</summary>
    /// <param name="client">The client.</param>
    /// <param name="name">The command.</param>
    /// <param name="parameters">The parameters as JSON text.</param>
    /// <returns>A task.</returns>
    private static async Task _RunOverMcpAsync(McpClient client, string name, string parameters)
    {
        CallToolResult result = await client.CallToolAsync("run_command", new Dictionary<string, object?>
        {
            ["name"] = name,
            ["parameters"] = JsonDocument.Parse(parameters).RootElement.Clone(),
        });
        if (result.IsError == true)
        {
            throw new InvalidOperationException(result.StructuredContent?.GetRawText());
        }
    }

    /// <summary>The row of one instance in <c>instances.list</c> over REST.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="target">The instance, for example <c>counter:1</c>.</param>
    /// <returns>The row.</returns>
    private static async Task<JsonElement> _RowAsync(UiSample sample, string target)
    {
        using JsonDocument list = JsonDocument.Parse(await Shells.RunAsync(sample, "instances.list"));
        return list.RootElement.GetProperty("entries").EnumerateArray().Single(row => row.GetProperty("target").GetString()
            == target).Clone();
    }

    /// <summary>The display name and the color of the counter on the Counter page of a window.</summary>
    /// <param name="page">The window.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Name(IPage page) => page.Locator("[data-test=counter-name]");

    #endregion

    [Test, Property("Card", "TEST-INSTANCE-IDENTITY")]
    public async Task AgentRenamesAndRecolorsAndEveryWindowFollows()
    {
        (UiSample sample, CoreComposition core) = await _StartAsync();
        await using (sample)
        {
            // Two windows on counter 1's page (the shown page is shared by every window of the run).
            _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"counter\",\"parameters\":{\"instance\":1}}");
            await Page.SetViewportSizeAsync(1280, 900);
            await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
            IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);
            JsonElement before = await _RowAsync(sample, "counter:1");
            foreach (IPage window in (IPage[])[Page, other])
            {
                await Assertions.Expect(_Name(window)).ToHaveTextAsync("Front door");
                await Assertions.Expect(_Name(window)).ToHaveAttributeAsync("data-color", "4");
            }

            // An agent renames counter 1 and sets color 2 over MCP; both windows follow without a reload.
            await using McpClient mcp = await _ConnectAsync(sample);
            await _RunOverMcpAsync(mcp, "instances.rename", "{\"target\":\"counter:1\",\"name\":\"Back door\"}");
            await _RunOverMcpAsync(mcp, "instances.setColor", "{\"target\":\"counter:1\",\"color\":2}");
            foreach (IPage window in (IPage[])[Page, other])
            {
                await Assertions.Expect(_Name(window)).ToHaveTextAsync("Back door");
                await Assertions.Expect(_Name(window)).ToHaveAttributeAsync("data-color", "2");
            }

            JsonElement after = await _RowAsync(sample, "counter:1");
            using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":100}"));
            string[] changes = [.. log.RootElement.GetProperty("entries").EnumerateArray()
                .Where(static entry => entry.GetProperty("name").GetString()!.StartsWith("instances.", StringComparison.Ordinal))
                .Where(static entry => entry.GetProperty("name").GetString() != "instances.list")
                .Select(static entry => entry.GetProperty("name").GetString() + "/" + entry.GetProperty("origin").GetString())];

            // A counter the application adds without a name shows its id as its name.
            bool added = core.Targets.TryAdd(new TargetInstanceId("counter", "3"), out string? problem);
            JsonElement unnamed = await _RowAsync(sample, "counter:3");

            await Assert.That(before.GetProperty("kind").GetString()).IsEqualTo("counter");
            await Assert.That(before.GetProperty("kindName").GetString()).IsEqualTo("Counter");
            await Assert.That(before.GetProperty("instance").GetString()).IsEqualTo("1");
            await Assert.That(before.GetProperty("name").GetString()).IsEqualTo("Front door");
            await Assert.That(before.GetProperty("color").GetInt32()).IsEqualTo(4);
            await Assert.That(before.GetProperty("colorName").GetString()).IsEqualTo("orange");
            await Assert.That(after.GetProperty("name").GetString()).IsEqualTo("Back door");
            await Assert.That(after.GetProperty("color").GetInt32()).IsEqualTo(2);
            await Assert.That(after.GetProperty("colorName").GetString()).IsEqualTo("green");
            await Assert.That(changes).Contains("instances.rename/mcp").And.Contains("instances.setColor/mcp");
            await Assert.That(added).IsTrue().Because(problem ?? string.Empty);
            await Assert.That(unnamed.GetProperty("name").GetString()).IsEqualTo("3");
            await Assert.That(unnamed.GetProperty("color").ValueKind).IsEqualTo(JsonValueKind.Null);
        }
    }
}

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>MCP over loopback HTTP against the in-process host, with the SDK's own client. Stateless.</summary>
internal static class McpHttp
{
    /// <summary>Connects an MCP client to <c>/mcp</c> of the sample.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The client name of the initialize call.</param>
    /// <param name="http">The HTTP client to send with (its User-Agent and its one connection), or null for a new
    /// one.</param>
    /// <returns>The client; the caller disposes it.</returns>
    public static async Task<McpClient> ConnectAsync(InProcessSample sample, string name = "mcp-test", HttpClient? http = null)
    {
        Dictionary<string, string> headers = new(StringComparer.Ordinal);
        if (sample.Token is { } token)
        {
            headers["Authorization"] = "Bearer " + token;
        }

        HttpClientTransportOptions options = new()
        {
            Endpoint = new Uri(sample.App.Address, "mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
            Name = name,
            AdditionalHeaders = headers,
        };
        HttpClientTransport transport = http is null
            ? new HttpClientTransport(options)
            : new HttpClientTransport(options, http, loggerFactory: null, ownsHttpClient: false);
        McpClientOptions client = new() { ClientInfo = new Implementation { Name = name, Version = "1.0" } };
        return await McpClient.CreateAsync(transport, client).ConfigureAwait(false);
    }

    /// <summary>Runs one command through <c>run_command</c>.</summary>
    /// <param name="client">The client.</param>
    /// <param name="name">The command.</param>
    /// <param name="parameters">The parameters as JSON text.</param>
    /// <returns>The tool result.</returns>
    public static Task<CallToolResult> RunAsync(McpClient client, string name, string parameters = "{}") =>
        client.CallToolAsync("run_command", new Dictionary<string, object?>
        {
            ["name"] = name,
            ["parameters"] = JsonDocument.Parse(parameters).RootElement.Clone(),
        }).AsTask();

    /// <summary>The structured content of a tool result as JSON text.</summary>
    /// <param name="result">The result.</param>
    /// <returns>The JSON text.</returns>
    /// <exception cref="InvalidOperationException">The result has no structured content.</exception>
    public static string Json(CallToolResult result) => result.StructuredContent is { } content
        ? content.GetRawText()
        : throw new InvalidOperationException("The tool result has no structured content.");
}

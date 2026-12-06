// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>Agent clients as separate connections, and reads of the run that make no HTTP request themselves.
/// Stateless.</summary>
internal static class AgentHttp
{
    /// <summary>A client with its own single connection.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="userAgent">The raw User-Agent value, or null for none.</param>
    /// <returns>The client; the caller disposes it (which closes its connection).</returns>
    public static HttpClient Client(InProcessSample sample, string? userAgent = null)
    {
        SocketsHttpHandler handler = new() { MaxConnectionsPerServer = 1, PooledConnectionLifetime = Timeout
            .InfiniteTimeSpan };
        HttpClient client = new(handler) { BaseAddress = sample.App.Address, Timeout = TimeSpan.FromSeconds(60) };
        if (userAgent is not null)
        {
            _ = client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent);
        }

        return client;
    }

    /// <summary>POSTs a command over a given client.</summary>
    /// <param name="client">The client.</param>
    /// <param name="name">The command.</param>
    /// <param name="json">The parameters.</param>
    /// <returns>The status and body.</returns>
    public static async Task<(int Status, string Body)> PostAsync(HttpClient client, string name, string json = "{}")
    {
        using StringContent content = new(json, Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await client.PostAsync(new Uri(Invariant($"/api/commands/{name}"), UriKind.Relative),
            content).ConfigureAwait(false);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    /// <summary>GETs a path over a given client.</summary>
    /// <param name="client">The client.</param>
    /// <param name="path">The path.</param>
    /// <returns>The status and body.</returns>
    public static async Task<(int Status, string Body)> GetAsync(HttpClient client, string path = "/api/status")
    {
        using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative)).ConfigureAwait(
            false);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    /// <summary>Runs a command in process as the person (no HTTP request, so no agent client).</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The command.</param>
    /// <param name="json">The parameters.</param>
    /// <returns>The result JSON.</returns>
    /// <exception cref="InvalidOperationException">The command failed.</exception>
    public static async Task<JsonDocument> InProcessAsync(InProcessSample sample, string name, string json = "{}")
    {
        JsonCommandAnswer answer = await sample.Composition.Commands.RunJsonAsync(name, Encoding.UTF8.GetBytes(json),
            CommandOrigin.Ui, new(),
            CancellationToken.None).ConfigureAwait(false);
        return answer.Ok
            ? JsonDocument.Parse(answer.ResultJson!)
            : throw new InvalidOperationException(answer.Error?.Message);
    }

    /// <summary>One status field read in process.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="field">The field name.</param>
    /// <returns>The value.</returns>
    public static async Task<long> FieldAsync(InProcessSample sample, string field)
    {
        using JsonDocument status = await InProcessAsync(sample, "app.status").ConfigureAwait(false);
        return status.RootElement.GetProperty("fields").EnumerateArray().Single(item => item.GetProperty("name").GetString()
            == field)
            .GetProperty("value").GetInt64();
    }

    /// <summary>The agent parts of the run.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The parts.</returns>
    public static AgentParts Agents(InProcessSample sample)
    {
        AgentParts? agents = sample.App.Services.GetRequiredService<WebRegistrations>().Agents;
        return agents
            ?? throw new InvalidOperationException("No agent parts.");
    }

    /// <summary>Waits until a condition on the client list holds, re-checked on each change of the list (no polling
    /// sleep).</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="condition">The condition.</param>
    /// <param name="what">What is awaited, for the timeout message.</param>
    /// <returns>A task.</returns>
    /// <exception cref="TimeoutException">Not within 5 s.</exception>
    public static async Task UntilClientsAsync(InProcessSample sample, Func<AgentClients, bool> condition, string what)
    {
        AgentClients clients = Agents(sample).Clients;
        TaskCompletionSource met = new(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler check = (_, _) =>
        {
            if (condition(clients))
            {
                _ = met.TrySetResult();
            }
        };
        clients.Changed += check;
        try
        {
            check(null, EventArgs.Empty);
            await met.Task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        catch (TimeoutException exception)
        {
            throw new TimeoutException(Invariant($"Not within 5 s: {what}."), exception);
        }
        finally
        {
            clients.Changed -= check;
        }
    }

    /// <summary>Waits until a number of agent requests hold slots (spins on the count; the slots raise no
    /// event).</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="held">The count.</param>
    /// <returns>A task.</returns>
    /// <exception cref="TimeoutException">Not within 10 s.</exception>
    public static async Task UntilSlotsAsync(InProcessSample sample, int held)
    {
        AgentSlots slots = Agents(sample).Slots;
        bool reached = await Task.Run(() => SpinWait.SpinUntil(() => slots.InUse >= held, TimeSpan.FromSeconds(10)))
            .ConfigureAwait(false);
        if (!reached)
        {
            throw new TimeoutException(Invariant($"{held} agent requests did not hold slots in time."));
        }
    }

    /// <summary>Opens a gate of the agent test plugin in process.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="gate">The gate name.</param>
    /// <returns>A task.</returns>
    public static async Task OpenGateAsync(InProcessSample sample, string gate)
    {
        using JsonDocument opened = await InProcessAsync(sample, "test.gate.open", Invariant($"{{\"gate\":\"{gate}\"}}")).ConfigureAwait(false);
    }
}

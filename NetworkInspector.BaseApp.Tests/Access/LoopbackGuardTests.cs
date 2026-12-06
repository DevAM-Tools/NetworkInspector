// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Access;

/// <summary>The loopback guard: loopback-only binding, foreign <c>Host</c> and <c>Origin</c> refused before the body,
/// own authorities
/// accepted exactly, and no allocation per request.</summary>
public sealed class LoopbackGuardTests
{
    /// <summary>A request head with a body length but no body.</summary>
    /// <param name="host">The <c>Host</c> line value.</param>
    /// <param name="origin">The <c>Origin</c> line value, or null.</param>
    /// <returns>The head.</returns>
    private static string _CounterAddHead(string host, string? origin)
    {
        string originLine = origin is null
            ? string.Empty
            : Invariant($"Origin: {origin}\r\n");
        return Invariant($"POST /api/commands/sample.counter.add HTTP/1.1\r\nHost: {host}\r\n{originLine}")
            + "Content-Type: application/json\r\nContent-Length: 1000\r\n\r\n";
    }

    /// <summary>A <c>GET /api/status</c> head.</summary>
    /// <param name="hostLine">The whole <c>Host</c> line with its line end, or empty for none.</param>
    /// <param name="origin">The <c>Origin</c> value, or null.</param>
    /// <returns>The head.</returns>
    private static string _StatusHead(string hostLine, string? origin)
    {
        string originLine = origin is null
            ? string.Empty
            : Invariant($"Origin: {origin}\r\n");
        return Invariant($"GET /api/status HTTP/1.1\r\n{hostLine}{originLine}\r\n");
    }

    [Test, Property("Card", "TEST-AGENT-LOOPBACK")]
    [Category("Slow")] // Slow by design: starts the web host in process.
    public async Task ForeignHostAndOriginAreRefusedBeforeTheBody()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        IServerAddressesFeature addresses = sample.App.Services.GetRequiredService<IServer>().Features
            .Get<IServerAddressesFeature>()!;
        await Assert.That(addresses.Addresses.Count).IsGreaterThan(0);
        foreach (string address in addresses.Addresses)
        {
            await Assert.That(IPAddress.IsLoopback(IPAddress.Parse(new Uri(address).Host))).IsTrue();
        }

        SampleCounter counter = sample.App.Services.GetRequiredService<SampleCounter>();
        long before = counter.Read();
        int port = sample.App.Address.Port;

        // The body of 1,000 bytes is announced and never sent: an answer within the wait proves the check ran before
        // the body.
        int foreignHost = await RawHttp.StatusAsync(port, _CounterAddHead("evil.example", null));
        int foreignOrigin = await RawHttp.StatusAsync(port, _CounterAddHead(Invariant($"127.0.0.1:{port}"), "http://evil.example"));

        await Assert.That(foreignHost).IsEqualTo(400);
        await Assert.That(foreignOrigin).IsEqualTo(403);
        await Assert.That(counter.Read()).IsEqualTo(before);
    }

    [Test, Property("Card", "TEST-AGENT-LOOPBACK-HOST")]
    [Category("Slow")] // Slow by design: starts the web host in process.
    public async Task OwnAuthoritiesPassAndNearMissesFail()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        int port = sample.App.Address.Port;
        string own = Invariant($"Host: 127.0.0.1:{port}\r\n");

        await Assert.That(await RawHttp.StatusAsync(port, _StatusHead(own, null))).IsEqualTo(200);
        await Assert.That(await RawHttp.StatusAsync(port, _StatusHead(own, Invariant($"http://127.0.0.1:{port}")))).IsEqualTo(200);
        await Assert.That(await RawHttp.StatusAsync(port, _StatusHead(Invariant($"Host: 127.0.0.1:{port + 1}\r\n"), null))).IsEqualTo(400);
        await Assert.That(await RawHttp.StatusAsync(port, _StatusHead("Host: 127.0.0.1\r\n", null))).IsEqualTo(400);
        await Assert.That(await RawHttp.StatusAsync(port, _StatusHead(string.Empty, null))).IsEqualTo(400);
        await Assert.That(await RawHttp.StatusAsync(port, _StatusHead(own, "null"))).IsEqualTo(403);
        await Assert.That(await RawHttp.StatusAsync(port, _StatusHead(own, Invariant($"http://127.0.0.1:{port + 1}")))).IsEqualTo(403);
    }

    [Test]
    public async Task GuardAllocatesNothingPerRequest()
    {
        LoopbackGuardMiddleware guard = new(static _ => Task.CompletedTask);
        DefaultHttpContext context = new();
        context.Connection.LocalPort = 5000;
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        context.Request.Headers.Host = "127.0.0.1:5000";
        context.Request.Headers.Origin = "http://127.0.0.1:5000";

        // The first call builds the cached authorities of the port; the measured rounds reuse them.
        await guard.InvokeAsync(context);
        long least = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int call = 0; call < 1_000; call++)
            {
                _ = guard.InvokeAsync(context);
            }

            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - start);
        }

        await Assert.That(least).IsEqualTo(0L);
        await Assert.That(context.Response.StatusCode).IsEqualTo(200);
    }
}

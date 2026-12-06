// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>The window connections: tracked while open, aborted at the stop, refused afterwards.</summary>
public sealed class WindowConnectionsTests
{
    /// <summary>A request whose abort is recorded.</summary>
    /// <returns>The context and its lifetime feature.</returns>
    private static (DefaultHttpContext Context, RecordingLifetime Lifetime) _Request()
    {
        DefaultHttpContext context = new();
        RecordingLifetime lifetime = new();
        context.Features.Set<Microsoft.AspNetCore.Http.Features.IHttpRequestLifetimeFeature>(lifetime);
        return (context, lifetime);
    }

    [Test]
    public async Task OpenRequestsAreAbortedAndLaterOnesRefused()
    {
        using WindowConnections connections = new();
        (DefaultHttpContext open, RecordingLifetime openLifetime) = _Request();
        (DefaultHttpContext ended, RecordingLifetime endedLifetime) = _Request();

        await Assert.That(connections.TryEnter(open, out _)).IsTrue();
        bool endedEntered = connections.TryEnter(ended, out CancellationTokenRegistration endedEntry);
        connections.Leave(endedEntry);
        connections.CloseAll();

        await Assert.That(openLifetime.Aborted).IsTrue();
        await Assert.That(endedLifetime.Aborted).IsFalse();
        await Assert.That(endedEntered).IsTrue();
        await Assert.That(connections.TryEnter(_Request().Context, out _)).IsFalse();
        await Assert.That(connections.Count).IsEqualTo(1);
    }

    [Test]
    public async Task StopNeverAbortsARequestThatEndedWhileItRuns()
    {
        // Requests end (leave, then the server disposes their context, as Kestrel does) on another thread while the
        // stop aborts the
        // open ones: an abort that reached a disposed context threw ObjectDisposedException from CloseAll.
        for (int round = 0; round < 20; round++)
        {
            using WindowConnections connections = new();
            DefaultHttpContext[] contexts = [.. Enumerable.Range(0, 200).Select(static _ => _Request().Context)];
            CancellationTokenRegistration[] entries = new CancellationTokenRegistration[contexts.Length];
            for (int index = 0; index < contexts.Length; index++)
            {
                _ = connections.TryEnter(contexts[index], out entries[index]);
            }

            using Barrier start = new(2);
            Task ending = Task.Run(() =>
            {
                start.SignalAndWait();
                for (int index = 0; index < contexts.Length; index++)
                {
                    connections.Leave(entries[index]);
                    contexts[index].Uninitialize();
                }
            });
            Task stopping = Task.Run(() =>
            {
                start.SignalAndWait();
                connections.CloseAll();
            });

            await Task.WhenAll(ending, stopping);

            await Assert.That(connections.Count).IsEqualTo(0);
        }
    }

    [Test]
    public async Task MiddlewareTracksOnlyWindowPathsAndAnswers503WhenStopping()
    {
        WebRegistrations web = new();
        int reached = 0;
        WindowConnectionMiddleware middleware = new(context =>
        {
            reached++;
            return Task.CompletedTask;
        }, web);
        (DefaultHttpContext rest, _) = _Request();
        rest.Request.Path = "/api/status";
        (DefaultHttpContext window, _) = _Request();
        window.Request.Path = "/_blazor/negotiate";

        await middleware.InvokeAsync(window);
        web.Connections.CloseAll();
        (DefaultHttpContext late, _) = _Request();
        late.Request.Path = "/_blazor";
        await middleware.InvokeAsync(late);
        await middleware.InvokeAsync(rest);

        await Assert.That(reached).IsEqualTo(2);
        await Assert.That(late.Response.StatusCode).IsEqualTo(503);
        await Assert.That(web.Connections.Count).IsEqualTo(0);
    }

    /// <summary>A lifetime feature that records <see cref="Abort"/>.</summary>
    private sealed class RecordingLifetime : Microsoft.AspNetCore.Http.Features.IHttpRequestLifetimeFeature
    {
        /// <summary>Whether the request was aborted.</summary>
        public bool Aborted { get; private set; }

        /// <inheritdoc/>
        public CancellationToken RequestAborted { get; set; }

        /// <inheritdoc/>
        public void Abort() => Aborted = true;
    }
}

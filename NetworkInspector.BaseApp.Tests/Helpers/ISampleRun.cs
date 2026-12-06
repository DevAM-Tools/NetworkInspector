// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>A running sample as a journey uses it, whether it runs as a process (<see cref="RunningSample"/>) or in the
/// test process
/// (the UI tests' <c>UiSample</c>): its addresses, its folder, its output, and its REST calls.</summary>
/// <remarks>Names no type of a NetworkInspector assembly, so the UI test project compiles it in too. Implementations
/// are not
/// thread-safe as a whole; one per test.</remarks>
internal interface ISampleRun : IAsyncDisposable
{
    /// <summary>The printed address; with the token on it is the start link.</summary>
    Uri Address { get; }

    /// <summary><c>http://127.0.0.1:{port}/</c> whatever the printed address is.</summary>
    Uri Root { get; }

    /// <summary>The settings folder.</summary>
    string SettingsPath { get; }

    /// <summary>The token of the last token line, or null.</summary>
    string? Token { get; }

    /// <summary>A client with base address <see cref="Root"/> that sends the bearer token once it is known.</summary>
    HttpClient Http { get; }

    /// <summary>Standard output so far.</summary>
    string StandardOutput { get; }

    /// <summary>Standard error so far.</summary>
    string StandardError { get; }

    /// <summary>Closes the open connections of <see cref="Http"/> (a fresh client takes its place).</summary>
    void CloseConnections();

    /// <summary>Completes with the token of the next token line; bounded wait, 10 s.</summary>
    /// <returns>The token.</returns>
    Task<string> NextTokenAsync();

    /// <summary>Reads the hash with <c>license.read</c> and runs <c>license.accept</c>.</summary>
    /// <returns>A task.</returns>
    Task AcceptLicensesAsync();

    /// <summary>POSTs <paramref name="json"/> to <c>/api/commands/{name}?{query}</c>; returns the answer
    /// body.</summary>
    /// <param name="name">The command.</param>
    /// <param name="json">The parameters.</param>
    /// <param name="query">The query, or null.</param>
    /// <returns>The answer.</returns>
    Task<JsonDocument> PostCommandAsync(string name, string json, string? query = null);

    /// <summary>Runs <c>settings.set</c> and <c>settings.apply</c> of one key; throws with the answer when either is
    /// refused.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value text.</param>
    /// <param name="scope"><c>profile</c> or <c>application</c>.</param>
    /// <returns>A task.</returns>
    Task SetSettingAsync(string key, string value, string scope = "profile");

    /// <summary>The texts of every message in the list (<c>messages.list</c>).</summary>
    /// <returns>The texts, oldest first as the list answers.</returns>
    Task<IReadOnlyList<string>> MessageTextsAsync();
}

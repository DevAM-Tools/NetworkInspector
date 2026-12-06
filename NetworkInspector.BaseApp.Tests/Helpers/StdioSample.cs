// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>The sample apphost in <c>--mcp-stdio</c> mode with a line-based JSON-RPC client on its standard
/// streams.</summary>
/// <remarks>The client chooses its own request ids, so a test can send the id a forged line used. Every standard output
/// line is
/// recorded, so a test can check that each one is a JSON-RPC message. Thread safety: one test drives one instance; the
/// output
/// reader runs on its own task and hands lines over a channel.</remarks>
internal sealed class StdioSample : IAsyncDisposable
{
    /// <summary>How long one answer may take.</summary>
    private static readonly TimeSpan _Wait = TimeSpan.FromSeconds(30);

    /// <summary>The process.</summary>
    private readonly Process _Process;

    /// <summary>Lines of standard output not yet consumed.</summary>
    private readonly Channel<string> _Lines = Channel.CreateUnbounded<string>();

    /// <summary>Every standard output line, in order.</summary>
    private readonly List<string> _AllLines = [];

    /// <summary>Standard error.</summary>
    private readonly StringBuilder _Error = new();

    /// <summary>The reader of standard output.</summary>
    private readonly Task _Reader;

    /// <summary>Whether the folder is deleted at the end.</summary>
    private readonly bool _OwnsFolder;

    /// <summary>Starts the process.</summary>
    /// <param name="process">The configured process.</param>
    /// <param name="folder">The settings folder.</param>
    /// <param name="ownsFolder">Whether the folder is deleted at the end.</param>
    private StdioSample(Process process, string folder, bool ownsFolder)
    {
        _Process = process;
        SettingsPath = folder;
        _OwnsFolder = ownsFolder;
        process.ErrorDataReceived += (_, data) =>
        {
            if (data.Data is { } line)
            {
                lock (_Error)
                {
                    _ = _Error.AppendLine(line);
                }
            }
        };
        _ = process.Start();
        process.BeginErrorReadLine();
        _Reader = Task.Run(_ReadAsync);
    }

    /// <summary>The settings folder.</summary>
    public string SettingsPath { get; }

    /// <summary>Every standard output line so far.</summary>
    public IReadOnlyList<string> OutputLines
    {
        get
        {
            lock (_AllLines)
            {
                return [.. _AllLines];
            }
        }
    }

    /// <summary>Standard error so far.</summary>
    public string Error
    {
        get
        {
            lock (_Error)
            {
                return _Error.ToString();
            }
        }
    }

    /// <summary>Starts <c>sample --mcp-stdio --settings-path &lt;temp&gt;</c> with more arguments.</summary>
    /// <param name="arguments">More arguments.</param>
    /// <returns>The running session (not yet initialized).</returns>
    public static StdioSample Start(params string[] arguments) =>
        StartIn(TestRunTemp.CreateFolder("ni-stdio-").FullName, ownsFolder: true, arguments);

    /// <summary>Starts on a given folder.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="ownsFolder">Whether the folder is deleted at the end.</param>
    /// <param name="arguments">More arguments.</param>
    /// <returns>The running session.</returns>
    public static StdioSample StartIn(string folder, bool ownsFolder, params string[] arguments)
    {
        ProcessStartInfo start = new(RunningSample.SamplePath())
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        start.ArgumentList.Add("--mcp-stdio");
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.ArgumentList.Add("--settings-path");
        start.ArgumentList.Add(folder);
        return new StdioSample(new Process { StartInfo = start, EnableRaisingEvents = true }, folder, ownsFolder);
    }

    /// <summary>Initializes the session as client <paramref name="name"/> and sends the initialized
    /// notification.</summary>
    /// <param name="name">The client name.</param>
    /// <returns>The initialize result.</returns>
    public async Task<JsonElement> InitializeAsync(string name = "stdio-test")
    {
        JsonElement result = await RequestAsync(1, "initialize", new Dictionary<string, object?>
        {
            ["protocolVersion"] = "2025-06-18",
            ["capabilities"] = new Dictionary<string, object?>(),
            ["clientInfo"] = new Dictionary<string, object?> { ["name"] = name, ["version"] = "1.0" },
        }).ConfigureAwait(false);
        await SendAsync(JsonSerializer.Serialize(new Dictionary<string, object?> { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" }))
            .ConfigureAwait(false);
        return result;
    }

    /// <summary>Calls one tool and returns its result object (content, structuredContent, isError).</summary>
    /// <param name="id">The request id.</param>
    /// <param name="tool">The tool.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The result.</returns>
    public Task<JsonElement> CallToolAsync(long id, string tool, object? arguments = null) =>
        RequestAsync(id, "tools/call", new Dictionary<string, object?> { ["name"] = tool, ["arguments"] = arguments ?? new Dictionary<string,
            object?>() });

    /// <summary>Sends one request and waits for the answer with the same id; other lines (notifications) are
    /// skipped.</summary>
    /// <param name="id">The request id.</param>
    /// <param name="method">The method.</param>
    /// <param name="parameters">The params, or null.</param>
    /// <returns>The result element.</returns>
    /// <exception cref="InvalidOperationException">The answer is an error, or the process ended.</exception>
    public async Task<JsonElement> RequestAsync(long id, string method, object? parameters = null)
    {
        Dictionary<string, object?> request = new() { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method };
        if (parameters is not null)
        {
            request["params"] = parameters;
        }

        await SendAsync(JsonSerializer.Serialize(request)).ConfigureAwait(false);
        return await AnswerAsync(id).ConfigureAwait(false);
    }

    /// <summary>Waits for the answer with an id.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The result element.</returns>
    /// <exception cref="InvalidOperationException">The answer is an error, or the process ended.</exception>
    public async Task<JsonElement> AnswerAsync(long id)
    {
        using CancellationTokenSource timeout = new(_Wait);
        while (true)
        {
            string line;
            try
            {
                line = await _Lines.Reader.ReadAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or ChannelClosedException)
            {
                throw new InvalidOperationException(Invariant($"No answer to id {id}. Error: {Error}"), exception);
            }

            using JsonDocument message = JsonDocument.Parse(line);
            if (message.RootElement.TryGetProperty("id", out JsonElement answerId) && answerId.ValueKind == JsonValueKind
                .Number
                && answerId.GetInt64() == id)
            {
                if (message.RootElement.TryGetProperty("error", out JsonElement error))
                {
                    throw new InvalidOperationException(Invariant($"Answer {id} is an error: {error.GetRawText()}"));
                }

                return message.RootElement.GetProperty("result").Clone();
            }
        }
    }

    /// <summary>Writes one line to the process's standard input.</summary>
    /// <param name="line">The JSON text.</param>
    /// <returns>A task.</returns>
    public async Task SendAsync(string line)
    {
        await _Process.StandardInput.WriteAsync(line + "\n").ConfigureAwait(false);
        await _Process.StandardInput.FlushAsync().ConfigureAwait(false);
    }

    /// <summary>Closes standard input and waits for the exit (bounded, 30 s).</summary>
    /// <returns>The exit code.</returns>
    /// <exception cref="TimeoutException">The process did not end.</exception>
    public async Task<int> EndInputAsync()
    {
        _Process.StandardInput.Close();
        using CancellationTokenSource timeout = new(_Wait);
        try
        {
            await _Process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception)
        {
            throw new TimeoutException(Invariant($"The stdio session did not end. Error: {Error}"), exception);
        }

        await _Reader.ConfigureAwait(false);
        return _Process.ExitCode;
    }

    /// <summary>Reads standard output line by line until it ends.</summary>
    /// <returns>A task.</returns>
    private async Task _ReadAsync()
    {
        while (await _Process.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            lock (_AllLines)
            {
                _AllLines.Add(line);
            }

            _ = _Lines.Writer.TryWrite(line);
        }

        _ = _Lines.Writer.TryComplete();
    }

    /// <summary>Ends the session (input closed; a kill after 10 s) and deletes the folder it owns.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        if (!_Process.HasExited)
        {
            try
            {
                _Process.StandardInput.Close();
                using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
                await _Process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException
                or InvalidOperationException
                or IOException)
            {
                _Process.Kill(entireProcessTree: true);
            }
        }

        _Process.Dispose();
        if (_OwnsFolder)
        {
            try
            {
                Directory.Delete(SettingsPath, recursive: true);
            }
            catch (IOException)
            {
                // A file still held by an ending process: the temporary folder stays.
            }
        }
    }
}

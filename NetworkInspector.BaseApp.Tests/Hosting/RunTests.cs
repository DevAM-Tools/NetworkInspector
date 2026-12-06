// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>Runs of <c>BaseApp.RunAsync</c> in process that end before or instead of listening.</summary>
public sealed class RunTests
{
    /// <summary>Seams with string writers and no browser, listening on <paramref name="listen"/>.</summary>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="listen">The listen address.</param>
    /// <returns>The seams.</returns>
    internal static HostSeams Seams(StringWriter output, StringWriter error, IPAddress listen) =>
        new(output, error, TextReader.Null, new NoBrowser(), TimeProvider.System, OwnsProcess: false, PortOverride: 0,
            listen, Started: null);

    [Test, Property("Card", "TEST-APP-START-FAILURE-CASES")]
    [Category("Slow")] // Slow by design: composes the core twice and tries a real bind.
    public async Task BindFailureExitsOneAndCancelledStartExitsZero()
    {
        using TempFolder temp = new();

        // 192.0.2.1 (TEST-NET-1) is no address of this machine, so the bind fails as a loopback bind fails.
        using StringWriter bindOutput = new();
        using StringWriter bindError = new();
        BaseApp unbindable = InProcessSample.Build(temp.Combine("a"), null);
        int bindExit = await unbindable.RunAsync(Seams(bindOutput, bindError, IPAddress.Parse("192.0.2.1")), CancellationToken
            .None);

        using StringWriter cancelOutput = new();
        using StringWriter cancelError = new();
        BaseApp cancelled = InProcessSample.Build(temp.Combine("b"), null);
        int cancelExit = await cancelled.RunAsync(Seams(cancelOutput, cancelError, IPAddress.Loopback),
            new CancellationToken(canceled: true));

        string[] bindLines = bindError.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions
            .TrimEntries);
        await Assert.That(bindExit).IsEqualTo(1);
        await Assert.That(bindLines.Length).IsEqualTo(1);
        await Assert.That(bindLines[0]).StartsWith("Cannot listen on 127.0.0.1");
        await Assert.That(cancelExit).IsEqualTo(0);
        await Assert.That(cancelError.ToString()).IsEmpty();
    }

    [Test]
    public async Task SecondRunThrows()
    {
        using TempFolder temp = new();
        using StringWriter output = new();
        using StringWriter error = new();
        BaseApp app = InProcessSample.Build(temp.Combine("s"), null, "--help");

        int first = await app.RunAsync(Seams(output, error, IPAddress.Loopback), CancellationToken.None);

        await Assert.That(first).IsEqualTo(0);
        await Assert.That(async () => await app.RunAsync(Seams(output, error, IPAddress.Loopback), CancellationToken
            .None))
            .Throws<InvalidOperationException>();
    }
}

/// <summary>A broken identity ends the start before anything is created.</summary>
public sealed class IdentityTests
{
    [Test, Property("Card", "TEST-BASE-IDENTITY-INVALID")]
    [Arguments("", "1.0.0", "Application identity: Name is empty.")]
    [Arguments("Test", "", "Application identity: Version is empty.")]
    [Arguments("Test", "1.0", "Application identity: Version is not a semantic version.")]
    public async Task InvalidIdentityExitsTwoAndCreatesNoFolder(string name, string version, string sentence)
    {
        using TempFolder temp = new();
        string folder = temp.Combine("s");
        using StringWriter output = new();
        using StringWriter error = new();
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["--settings-path", folder, "--no-browser"],
            new ApplicationIdentity(name, "Test", "TestApp", version));
        BaseApp app = builder.Build();

        int exit = await app.RunAsync(RunTests.Seams(output, error, IPAddress.Loopback), CancellationToken.None);

        await Assert.That(exit).IsEqualTo(2);
        await Assert.That(error.ToString().Trim()).IsEqualTo(sentence);
        await Assert.That(output.ToString()).IsEmpty();
        await Assert.That(Directory.Exists(folder)).IsFalse();
    }
}

/// <summary>The port fallback of the host.</summary>
public sealed class WebHostTests
{
    [Test]
    [Category("Slow")] // Slow by design: starts the web host in process.
    public async Task TakenPortFallsBack()
    {
        TcpListener held = new(IPAddress.Loopback, 0);
        held.Start();
        try
        {
            int preferred = ((IPEndPoint)held.LocalEndpoint).Port;
            await using InProcessSample sample = await InProcessSample.StartAsync(adjust: seams =>
                seams with { PortOverride = preferred });

            await Assert.That(sample.App.Address.Port).IsNotEqualTo(preferred);
            await Assert.That(sample.Output.ToString()).Contains(sample.App.Address.AbsoluteUri);
            await Assert.That(sample.Composition.Messages.Read().Select(static entry => entry.Text))
                .Contains(Invariant($"Port {preferred} is taken; Sample Application uses {sample.App.Address.Port}"));
        }
        finally
        {
            held.Stop();
            held.Dispose();
        }
    }

    [Test, Property("Card", "TEST-APP-PORT-AUTO")]
    [Category("Slow")] // Slow by design: starts the web host in process five times.
    public async Task PortAutoListensOnAFreePortAtEachStartWithoutTheTakenPortMessage()
    {
        // The stored app.port is a port held here: a run that still used it would fall back and say so in an Info
        // message.
        TcpListener held = new(IPAddress.Loopback, 0);
        held.Start();
        List<PortRun> runs = [];
        try
        {
            int stored = ((IPEndPoint)held.LocalEndpoint).Port;
            await using InProcessSample seed = await InProcessSample.StartAsync();
            await seed.AcceptLicensesAsync();
            await seed.SetSettingAsPersonAsync("app.port", stored.ToString(CultureInfo.InvariantCulture));
            _ = await seed.StopAsync();
            string folder = seed.SettingsPath;

            // Switch off: --port auto for one run; without it the stored app.port stays in use. The second run then
            // turns the switch on.
            PortRun once = await PortRun.StartAsync(runs, folder, "--port", "auto");
            string[] onceMessages = once.TakenPortMessages();
            _ = await once.StopAsync();
            PortRun plain = await PortRun.StartAsync(runs, folder);
            string[] plainMessages = plain.TakenPortMessages();
            await plain.SetAsync("app.portAuto", "true");
            _ = await plain.StopAsync();

            // Switch on: two runs side by side on the same settings folder, as two starts of the application would run.
            PortRun first = await PortRun.StartAsync(runs, folder);
            PortRun second = await PortRun.StartAsync(runs, folder);
            string[] sideBySideMessages = [.. first.TakenPortMessages(), .. second.TakenPortMessages()];
            _ = await first.StopAsync();
            _ = await second.StopAsync();

            // Refused: 0 is no way to ask for a system port, and only the exact word auto is.
            (int zeroExit, string zeroError) = await _RunToEndAsync(folder, "--port", "0");
            (int wordExit, string wordError) = await _RunToEndAsync(folder, "--port", "automatic");

            await Assert.That(once.App.Address.Port).IsNotEqualTo(stored);
            await Assert.That(once.Output.ToString()).Contains(once.App.Address.AbsoluteUri);
            await Assert.That(onceMessages).IsEmpty();
            await Assert.That(plainMessages).IsEquivalentTo([Invariant($"Port {stored} is taken; Sample Application uses {plain.App.Address.Port}")]);
            await Assert.That(first.App.Address.Port).IsNotEqualTo(stored).And.IsNotEqualTo(second.App.Address.Port);
            await Assert.That(second.App.Address.Port).IsNotEqualTo(stored);
            await Assert.That(first.Output.ToString()).Contains(first.App.Address.AbsoluteUri);
            await Assert.That(second.Output.ToString()).Contains(second.App.Address.AbsoluteUri);
            await Assert.That(sideBySideMessages).IsEmpty();
            await Assert.That(zeroExit).IsEqualTo(ExitCodes.Usage);
            await Assert.That(zeroError).IsEqualTo("--port 0 is not a port between 1024 and 65535 or auto.");
            await Assert.That(wordExit).IsEqualTo(ExitCodes.Usage);
            await Assert.That(wordError).IsEqualTo("--port automatic is not a port between 1024 and 65535 or auto.");
        }
        finally
        {
            foreach (PortRun run in runs)
            {
                _ = await run.StopAsync();
            }

            held.Stop();
            held.Dispose();
        }
    }

    [Test]
    [Category("Slow")] // Slow by design: starts the web host in process.
    public async Task PortNumberWinsOverTheSwitchForOneRun()
    {
        // The number names a held port: a run that used it falls back and says so; a run that took the switch would
        // not.
        TcpListener held = new(IPAddress.Loopback, 0);
        held.Start();
        List<PortRun> runs = [];
        using TempFolder temp = new();
        try
        {
            int preferred = ((IPEndPoint)held.LocalEndpoint).Port;
            PortRun run = await PortRun.StartAsync(runs, temp.Combine("s"), "--set", "app.portAuto=true", "--port",
                preferred.ToString(CultureInfo.InvariantCulture));
            string[] messages = run.TakenPortMessages();
            _ = await run.StopAsync();

            await Assert.That(messages).IsEquivalentTo([Invariant($"Port {preferred} is taken; Sample Application uses {run.App.Address.Port}")]);
        }
        finally
        {
            foreach (PortRun run in runs)
            {
                _ = await run.StopAsync();
            }

            held.Stop();
            held.Dispose();
        }
    }

    /// <summary>Runs the sample in process with <paramref name="arguments"/> until it ends by itself (a usage problem
    /// ends it before
    /// anything starts).</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The exit code and standard error without the final line break.</returns>
    private static async Task<(int Exit, string Error)> _RunToEndAsync(string folder, params string[] arguments)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        int exit = await InProcessSample.Build(folder, null, arguments).RunAsync(RunTests.Seams(output, error, IPAddress
            .Loopback), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(30));
        return (exit, error.ToString().Trim());
    }

    /// <summary>One in-process run of the sample on a given settings folder with the port choice of a real process: no
    /// port override,
    /// so <c>app.port</c>, <c>app.portAuto</c>, and <c>--port</c> decide. Not thread-safe; one per run.</summary>
    /// <param name="App">The running host.</param>
    /// <param name="Output">Standard output of the run: the address line.</param>
    /// <param name="Run">The run; its result is the exit code.</param>
    private sealed record PortRun(RunningApp App, StringWriter Output, Task<int> Run)
    {
        /// <summary>Starts the sample on <paramref name="folder"/> and returns once it listens; the run is added to
        /// <paramref name="runs"/>, so the test stops it also when an assertion fails.</summary>
        /// <param name="runs">The runs of the test.</param>
        /// <param name="folder">The settings folder.</param>
        /// <param name="arguments">Extra arguments.</param>
        /// <returns>The run.</returns>
        /// <exception cref="InvalidOperationException">The run ended before it listened.</exception>
        public static async Task<PortRun> StartAsync(List<PortRun> runs, string folder, params string[] arguments)
        {
            BaseApp app = InProcessSample.Build(folder, null, arguments);
            StringWriter output = new();
            TaskCompletionSource<RunningApp> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
            HostSeams seams = new(TextWriter.Synchronized(output), TextWriter.Null, TextReader.Null, new NoBrowser(),
                TimeProvider.System,
                OwnsProcess: false, PortOverride: null, IPAddress.Loopback, running => started.TrySetResult(running));
            Task<int> run = app.RunAsync(seams, CancellationToken.None);
            Task first = await Task.WhenAny(started.Task, run).WaitAsync(TimeSpan.FromSeconds(30));
            if (first != started.Task)
            {
                int code = await run;
                throw new InvalidOperationException(Invariant($"The sample ended with {code} before it listened."));
            }

            PortRun result = new(await started.Task, output, run);
            runs.Add(result);
            return result;
        }

        /// <summary>The taken-port messages of the run now (<c>Port … is taken; … uses …</c>).</summary>
        /// <returns>The texts.</returns>
        public string[] TakenPortMessages() =>
            [.. App.Composition.Messages.Read().Select(static entry => entry.Text).Where(static text => text.Contains(
                " is taken; ", StringComparison.Ordinal))];

        /// <summary>Sets and applies one application setting as the person, so it is stored for the next
        /// start.</summary>
        /// <param name="key">The key.</param>
        /// <param name="value">The value text.</param>
        /// <returns>A task.</returns>
        /// <exception cref="InvalidOperationException">The set or the apply was refused.</exception>
        public async Task SetAsync(string key, string value)
        {
            byte[] set = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["scope"] = "application", ["key"] = key, [
                "value"] = value });
            byte[] apply = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["scope"] = "application" });
            foreach ((string name, byte[] parameters) in ((string, byte[])[])[("settings.set", set), ("settings.apply", apply)])
            {
                JsonCommandAnswer answer = await App.Composition.Commands.RunJsonAsync(name, parameters, CommandOrigin
                    .Ui, new(), CancellationToken.None);
                if (!answer.Ok)
                {
                    throw new InvalidOperationException(answer.Error?.Message);
                }
            }
        }

        /// <summary>Asks the run to end and waits for it (bounded, 30 s); a run that ended already answers its code
        /// again.</summary>
        /// <returns>The exit code.</returns>
        public async Task<int> StopAsync()
        {
            App.Stop.Request();
            return await Run.WaitAsync(TimeSpan.FromSeconds(30));
        }
    }
}

/// <summary>The seams of a real process and of a test.</summary>
public sealed class HostSeamsTests
{
    [Test]
    [NotInParallel("Console")]
    public async Task ForProcessWritersCarryUtf8()
    {
        Encoding output = Console.OutputEncoding;
        Encoding input = Console.InputEncoding;
        try
        {
            HostSeams seams = HostSeams.ForProcess();

            await Assert.That(seams.Output.Encoding.CodePage).IsEqualTo(65001);
            await Assert.That(seams.Error.Encoding.CodePage).IsEqualTo(65001);
            await Assert.That(seams.OwnsProcess).IsTrue();
            await Assert.That(seams.PortOverride).IsNull();
        }
        finally
        {
            Console.OutputEncoding = output;
            Console.InputEncoding = input;
        }
    }

    [Test]
    [NotInParallel("Console")]
    public async Task TestSeamsLeaveTheConsoleAlone()
    {
        TextWriter before = Console.Out;
        using StringWriter output = new();
        using StringWriter error = new();

        HostSeams seams = RunTests.Seams(output, error, IPAddress.Loopback);

        await Assert.That(seams.Output).IsSameReferenceAs(output);
        await Assert.That(Console.Out).IsSameReferenceAs(before);
        await Assert.That(seams.OwnsProcess).IsFalse();
    }
}

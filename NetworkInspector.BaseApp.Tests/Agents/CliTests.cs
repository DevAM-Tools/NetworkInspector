// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>The command-line verbs as processes: one result object, parameters from a file, exit codes, and
/// confirm.</summary>
[Category("Slow")] // Slow by design: starts the sample and its command-line calls as processes.
public sealed class CliProcessTests
{
    /// <summary>The value of a counter result.</summary>
    /// <param name="output">Standard output of a --json call.</param>
    /// <returns>The value.</returns>
    private static long _Value(string output)
    {
        using JsonDocument result = JsonDocument.Parse(output);
        return result.RootElement.GetProperty("value").GetInt64();
    }

    [Test]
    [Property("Card", "TEST-AGENT-CLI")]
    public async Task RunWritesOneObjectReadsParamsFileAndRefusesUnknownOption()
    {
        await using RunningSample sample = await RunningSample.StartAsync();
        await sample.AcceptLicensesAsync();
        using TempFolder temp = new();
        string file = temp.Combine("p.json");
        await File.WriteAllTextAsync(file, "{\"amount\":3}");

        ProcessResult first = await sample.RunVerbAsync(null, "run", "sample.counter.add", "--param", "amount=2", "--json");
        ProcessResult fromFile = await sample.RunVerbAsync(null, "run", "sample.counter.add", "--params-file", file, "--json");
        ProcessResult unknown = await sample.RunVerbAsync(null, "run", "sample.counter.add", "--colour");

        await Assert.That(first.ExitCode).IsEqualTo(0).Because(first.Error);
        await Assert.That(first.Output.Trim().Split('\n').Length).IsEqualTo(1);
        await Assert.That(fromFile.ExitCode).IsEqualTo(0).Because(fromFile.Error);
        await Assert.That(_Value(fromFile.Output)).IsEqualTo(_Value(first.Output) + 3);
        await Assert.That(unknown.ExitCode).IsEqualTo(2);
        await Assert.That(unknown.Output).IsEmpty();
        await Assert.That(unknown.Error).Contains("run <command>");
    }

    [Test]
    [Property("Card", "TEST-AGENT-CLI-EXIT")]
    public async Task RefusalsExitOneAndConfirmRuns()
    {
        await using RunningSample sample = await RunningSample.StartAsync();
        await sample.AcceptLicensesAsync();
        using (JsonDocument created = await sample.PostCommandAsync("profiles.create", "{\"name\":\"Work\"}"))
        {
            RunningSample.ThrowUnlessOk(created);
        }

        ProcessResult mistyped = await sample.RunVerbAsync(null, "run", "sample.counter.add", "--param", "amount=x");
        ProcessResult unconfirmed = await sample.RunVerbAsync(null, "run", "profiles.delete", "--param", "name=Work");
        ProcessResult confirmed = await sample.RunVerbAsync(null, "run", "profiles.delete", "--param", "name=Work", "--yes");
        using JsonDocument profiles = await sample.PostCommandAsync("profiles.list", "{}");
        using TempFolder fresh = new();
        ProcessResult closed = await RunningSample.RunToEndAsync(fresh.Path, null, [], "run", "sample.counter.add", "--param", "amount=1");

        await Assert.That(mistyped.ExitCode).IsEqualTo(1);
        await Assert.That(mistyped.Error).Contains("InvalidParameters");
        await Assert.That(mistyped.Error).Contains("amount");
        await Assert.That(unconfirmed.ExitCode).IsEqualTo(1);
        await Assert.That(unconfirmed.Error).Contains("confirm");
        await Assert.That(confirmed.ExitCode).IsEqualTo(0).Because(confirmed.Error);
        await Assert.That(profiles.RootElement.GetProperty("result").GetProperty("names").EnumerateArray().Select(static name =>
            name.GetString()).ToArray())
            .DoesNotContain("Work");
        await Assert.That(closed.ExitCode).IsEqualTo(1);
        await Assert.That(closed.Error).Contains("LicenseNotAccepted");
    }
}

/// <summary>Attach or standalone by the number of running instances of a settings folder.</summary>
[Category("Slow")] // Slow by design: starts sample processes.
[NotInParallel]
public sealed class CliAttachTests
{
    /// <summary>The command-line entries of an instance's command log.</summary>
    /// <param name="sample">The instance.</param>
    /// <returns>The count of entries with origin cli.</returns>
    private static async Task<int> _CliEntriesAsync(RunningSample sample)
    {
        using JsonDocument log = await sample.PostCommandAsync("commands.log", "{}");
        return log.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray()
            .Count(static entry => entry.GetProperty("origin").GetString() == "cli");
    }

    [Test]
    [Property("Card", "TEST-AGENT-CLI-ATTACH-COUNT")]
    public async Task ZeroOrTwoInstancesRunStandaloneAndNeedsAppRefusesStandalone()
    {
        using TempFolder temp = new();
        string folder = temp.Combine("t");
        string plugins = TestPluginFolders.PathsOverride(TestPluginFolders.Of("AgentTestPlugin"));

        // Zero instances: standalone.
        ProcessResult none = await RunningSample.RunToEndAsync(folder, null, [], "run", "app.status");
        await Assert.That(none.ExitCode).IsEqualTo(0).Because(none.Error);

        // Two instances: standalone, neither instance logs the call.
        RunningSample a = await RunningSample.StartInAsync(folder, "--set", plugins);
        await a.AcceptLicensesAsync();
        RunningSample b = await RunningSample.StartInAsync(folder, "--set", plugins);
        try
        {
            ProcessResult two = await RunningSample.RunToEndAsync(folder, null, [], "run", "app.status");
            await Assert.That(two.ExitCode).IsEqualTo(0).Because(two.Error);
            await Assert.That(await _CliEntriesAsync(a)).IsEqualTo(0);
            await Assert.That(await _CliEntriesAsync(b)).IsEqualTo(0);
        }
        finally
        {
            await b.DisposeAsync();
        }

        // One instance: --standalone runs standalone; a command that needs the application refuses it there.
        try
        {
            ProcessResult standalone = await RunningSample.RunToEndAsync(folder, null, [], "run", "app.status", "--standalone");
            ProcessResult needsApp = await RunningSample.RunToEndAsync(folder, null, [], "run", "test.needs.app", "--standalone", "--set", plugins);
            ProcessResult attached = await RunningSample.RunToEndAsync(folder, null, [], "run", "test.needs.app");

            await Assert.That(standalone.ExitCode).IsEqualTo(0).Because(standalone.Error);
            await Assert.That(await _CliEntriesAsync(a)).IsEqualTo(1);
            await Assert.That(needsApp.ExitCode).IsEqualTo(1);
            await Assert.That(needsApp.Error).Contains("InvalidState");
            await Assert.That(needsApp.Error).Contains("needs a running Sample Application");
            await Assert.That(attached.ExitCode).IsEqualTo(0).Because(attached.Error);
        }
        finally
        {
            await a.DisposeAsync();
        }
    }
}

/// <summary>The access token of an attached call comes from standard input only, and the attach record holds no
/// secret.</summary>
[Category("Slow")] // Slow by design: one sample process and its command-line calls.
public sealed class CliAttachTokenTests
{
    [Test]
    [Property("Card", "TEST-AGENT-CLI-ATTACH-TOKEN")]
    public async Task StandardInputOnlyAndNoSecretInTheRecord()
    {
        await using RunningSample sample = await RunningSample.StartAsync("--set", "access.requireToken=true");
        string token = sample.Token!;
        KeyValuePair<string, string>[] environment = [new("SAMPLE_ACCESS_TOKEN", token), new("ACCESS_TOKEN", token)];

        ProcessResult without = await sample.RunVerbAsync(null, "run", "app.status", "--attach");
        ProcessResult fromEnvironment = await sample.RunVerbWithEnvironmentAsync(null, environment, "run", "app.status", "--attach");
        ProcessResult withToken = await sample.RunVerbAsync(token + "\n", "run", "app.status", "--attach", "--token-stdin", "--json");
        ProcessResult wrong = await sample.RunVerbAsync(new string('w', 43) + "\n", "run", "app.status", "--attach", "--token-stdin");
        ProcessResult empty = await sample.RunVerbAsync(string.Empty, "run", "app.status", "--attach", "--token-stdin");
        ProcessResult tooLong = await sample.RunVerbAsync(new string('l', 129) + "\n", "run", "app.status", "--attach", "--token-stdin");
        ProcessResult option = await sample.RunVerbAsync(null, "run", "app.status", "--token", token);
        ProcessResult standalone = await sample.RunVerbAsync(null, "run", "app.status", "--token-stdin", "--standalone");

        foreach (ProcessResult refused in (ProcessResult[])[without, fromEnvironment])
        {
            await Assert.That(refused.ExitCode).IsEqualTo(1);
            await Assert.That(refused.Error).Contains(VerbRunner.TokenRequiredSentence);
            await Assert.That(refused.Output).IsEmpty();
        }

        await Assert.That(withToken.ExitCode).IsEqualTo(0).Because(withToken.Error);
        await Assert.That(withToken.Output).Contains("sampleCounter");
        await Assert.That(withToken.Output + withToken.Error).DoesNotContain(token);
        await Assert.That(wrong.Error).Contains("The access token was not accepted.");
        await Assert.That(empty.Error).Contains("Standard input held no access token.");
        await Assert.That(tooLong.Error).Contains("The token on standard input is longer than 128 characters.");
        foreach (ProcessResult failed in (ProcessResult[])[wrong, empty, tooLong])
        {
            await Assert.That(failed.ExitCode).IsEqualTo(1);
        }

        await Assert.That(option.ExitCode).IsEqualTo(2);
        await Assert.That(option.Error).Contains("Unknown option --token for run.");
        await Assert.That(standalone.ExitCode).IsEqualTo(2);

        // The record of the instance: the five facts and the format version, no token.
        string record = Directory.EnumerateFiles(AttachRecords.Folder(SampleApplication.CreateIdentity()), "*.json")
            .Single(file => Path.GetFileName(file).StartsWith(Invariant($"{sample.ProcessId}-"), StringComparison
                .Ordinal));
        string text = await File.ReadAllTextAsync(record);
        using JsonDocument json = JsonDocument.Parse(text);
        string[] members = [.. json.RootElement.EnumerateObject().Select(static member => member.Name).Order(
            StringComparer.Ordinal)];

        await Assert.That(members).IsEquivalentTo(["address", "application", "formatVersion", "pid", "processStart", "settingsFolder"],
            CollectionOrdering.Matching);
        await Assert.That(text).DoesNotContain(token);
        await Assert.That(FilePermissions.IsUserOnly(record)).IsTrue();
    }
}

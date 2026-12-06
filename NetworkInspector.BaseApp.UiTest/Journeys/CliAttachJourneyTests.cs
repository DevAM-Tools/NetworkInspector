// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Journeys;

/// <summary>A command-line call attaches to the running instance and changes what its open window shows.</summary>
[Category("Slow")] // Slow by design: a browser, sample processes, and command-line calls.
[NotInParallel]
// Process test: the subject is the command line attaching to a running sample process.
[ParallelLimiter<ProcessTestLimit>]
public sealed class CliAttachJourneyTests : JourneyTest
{
    /// <summary>Opens the counter page (the sample's start page) and waits until the window is interactive.</summary>
    /// <param name="address">The printed address (root or start link).</param>
    /// <returns>The counter shown.</returns>
    private async Task<long> _OpenCounterAsync(Uri address)
    {
        await Page.GotoAsync(address.AbsoluteUri);
        await Page.Locator(".ni-shell[data-interactive='true']").WaitForAsync();
        return long.Parse(await Page.Locator("[data-counter-value]").InnerTextAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    [Test, Property("Card", "TEST-AGENT-CLI-ATTACH")]
    public async Task RunChangesTheOpenCounterPage()
    {
        await using RunningSample sample = await RunningSample.StartAsync();
        await sample.AcceptLicensesAsync();
        long before = await _OpenCounterAsync(sample.Address);

        ProcessResult call = await sample.RunVerbAsync(null, "run", "sample.counter.add", "--param", "amount=1");
        await Assertions.Expect(Page.Locator("[data-counter-value]")).ToHaveTextAsync(Invariant($"{before + 1}"));
        using JsonDocument log = await sample.PostCommandAsync("commands.log", "{}");
        bool fromCli = log.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray()
            .Any(static entry => entry.GetProperty("name").GetString() == "sample.counter.add" && entry.GetProperty("origin").GetString() == "cli");

        // Nothing runs on another folder: a forced attach fails.
        string empty = TestRunTemp.CreateFolder("ni-attach-none-").FullName;
        ProcessResult none = await RunningSample.RunToEndAsync(empty, null, [], "run", "sample.counter.add", "--param", "amount=1", "--attach");
        Directory.Delete(empty, recursive: true);

        await Assert.That(call.ExitCode).IsEqualTo(0).Because(call.Error);
        await Assert.That(fromCli).IsTrue();
        await Assert.That(none.ExitCode).IsEqualTo(1);
        await Assert.That(none.Error).Contains("No running Sample Application found");
    }

    [Test, Property("Card", "TEST-AGENT-CLI-ATTACH")]
    public async Task TokenOnNeedsStandardInputToken()
    {
        await using RunningSample sample = await RunningSample.StartAsync("--set", "access.requireToken=true");
        string token = sample.Token!;
        await sample.AcceptLicensesAsync();
        long before = await _OpenCounterAsync(sample.Address);

        ProcessResult without = await sample.RunVerbAsync(null, "run", "sample.counter.add", "--param", "amount=1");
        ProcessResult with = await sample.RunVerbAsync(token + "\n", "run", "sample.counter.add", "--param", "amount=1", "--token-stdin");
        await Assertions.Expect(Page.Locator("[data-counter-value]")).ToHaveTextAsync(Invariant($"{before + 1}"));

        await Assert.That(without.ExitCode).IsEqualTo(1);
        await Assert.That(without.Error).Contains("Access token required: pass it on standard input with --token-stdin");
        await Assert.That(without.Output).IsEmpty();
        await Assert.That(with.ExitCode).IsEqualTo(0).Because(with.Error);
    }
}

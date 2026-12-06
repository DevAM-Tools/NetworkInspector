// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Samples;

/// <summary>The sample counter's close line names the value that closing loses, only while there is one to lose (above
/// 0).</summary>
public sealed class SampleCounterTests
{
    [Test]
    public async Task CloseImpactNamesValue()
    {
        SampleCounter counter = new();
        _ = counter.Add(3);

        IReadOnlyList<CloseImpactLine> lines = counter.CloseImpact();

        await Assert.That(lines).IsEquivalentTo(new[] { new CloseImpactLine("Sample Application", "The counter value 3 is not kept") });
    }

    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    public async Task CloseImpactIsEmptyAtZeroAndBelow(int amount)
    {
        SampleCounter counter = new();
        _ = counter.Add(amount);

        IReadOnlyList<CloseImpactLine> lines = counter.CloseImpact();

        await Assert.That(lines.Count).IsEqualTo(0);
    }

    [Test]
    public async Task CloseImpactNamesTheFirstValueAboveZero()
    {
        SampleCounter counter = new();
        _ = counter.Add(1);

        IReadOnlyList<CloseImpactLine> lines = counter.CloseImpact();

        await Assert.That(lines).IsEquivalentTo(new[] { new CloseImpactLine("Sample Application", "The counter value 1 is not kept") });
    }
}

/// <summary>The sample's application-defined scope kind <c>counter</c> carries its own setting per instance.</summary>
[Category("Slow")] // Slow by design: a whole application in process.
public sealed class SampleSettingsTests
{
    [Test]
    public async Task CounterScopeRegistersStep()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        (int status, JsonDocument read) = await sample.PostCommandAsync("settings.read", "{\"scope\":\"counter:1\",\"key\":\"sample.counter.step\"}");
        string? value;
        using (read)
        {
            value = read.RootElement.GetProperty("result").GetProperty("rows")[0].GetProperty("valueText").GetString();
        }

        await Assert.That(status).IsEqualTo(200);
        await Assert.That(value).IsEqualTo("1");
    }
}

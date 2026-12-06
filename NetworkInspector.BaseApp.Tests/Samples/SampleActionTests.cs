// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Samples;

/// <summary>The sample's action <c>Reset to 0</c>: its state at 0 and above, its parameters for a hostile value, and
/// the reset
/// command's refusals.</summary>
public sealed class SampleResetActionTests
{
    /// <summary>The counter value <c>counter</c> of a JSON text.</summary>
    /// <param name="json">The text.</param>
    /// <returns>The value.</returns>
    private static string? _Counter(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("counter").GetString();
    }

    [Test]
    public async Task ResetIsDisabledAtZeroWithItsReasonAndEnabledAbove()
    {
        SampleCounter counter = new();
        ActionDefinition reset = counter.ResetAction();
        Subject one = new("counter", "1");
        TextRegistry texts = new();
        SampleTexts english = new();
        SampleTextsGerman german = new();
        texts.Add(english, SampleOwner.Name);
        texts.AddTranslation<SampleTexts>("de", german, SampleOwner.Name);

        ActionState atZero = reset.Check!(one); // Non-null: the sample's reset has a check.
        _ = counter.Add(3);
        ActionState atThree = reset.Check(one);

        await Assert.That(atZero.Enabled).IsFalse();
        await Assert.That(atZero.Reason?.Resolve(texts, "en")).IsEqualTo("Already 0");
        await Assert.That(atZero.Reason?.Resolve(texts, "de")).IsEqualTo("Bereits 0");
        await Assert.That(atThree).IsEqualTo(new());
        await Assert.That(reset.SubjectKind).IsEqualTo("counter");
    }

    [Test]
    public async Task ParametersKeepAValueWithAQuoteOneString()
    {
        string json = SampleCounter.ResetParameters(new Subject("counter", "1\",\"x\":\"2"));

        await Assert.That(_Counter(json)).IsEqualTo("1\",\"x\":\"2");
        await Assert.That(SampleCounter.ResetParameters(new Subject("counter", "1"))).IsEqualTo("{\"counter\":\"1\"}");
    }

    [Test]
    public async Task ResetWithoutCounterResetsAndANamedCounterBeforeTheCompositionIsNotFound()
    {
        SampleCounter counter = new();
        _ = counter.Add(4);

        CommandResult<CounterValue> named = await counter.ResetAsync(new CounterResetParameters("1"),
            null!); // The handler reads no context.
        long kept = counter.Read();
        CommandResult<CounterValue> plain = await counter.ResetAsync(new(), null!);

        await Assert.That(named.Error.Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(kept).IsEqualTo(4);
        await Assert.That(plain.Value!.Value).IsEqualTo(0);
    }
}

/// <summary>The reset and greeting commands behind the sample's counter actions, run over REST against the running
/// sample.</summary>
/// <remarks>Host effect: contained (in-process sample on a loopback port the system picks).</remarks>
[Category("Slow")] // Slow by design: a whole application in process.
public sealed class SampleActionCommandTests
{
    [Test]
    public async Task ResetRefusesACounterThatDoesNotExistOrIsNoInstanceTextAndChangesNothing()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        long before = sample.App.Services.GetRequiredService<SampleCounter>().Read();

        (int missingStatus, JsonDocument missing) = await sample.PostCommandAsync("sample.counter.reset", "{\"counter\":\"99\"}");
        (int brokenStatus, JsonDocument broken) = await sample.PostCommandAsync("sample.counter.reset", "{\"counter\":\"a b\"}");
        long after = sample.App.Services.GetRequiredService<SampleCounter>().Read();

        using (missing)
        using (broken)
        {
            await Assert.That(missingStatus).IsNotEqualTo(200);
            await Assert.That(missing.RootElement.GetProperty("error").GetProperty("code").GetString()).IsEqualTo("NotFound");
            await Assert.That(missing.RootElement.GetProperty("error").GetProperty("message").GetString()).IsEqualTo("There is no counter 99.");
            await Assert.That(brokenStatus).IsNotEqualTo(200);
            await Assert.That(broken.RootElement.GetProperty("error").GetProperty("code").GetString()).IsEqualTo("InvalidParameters");
            await Assert.That(broken.RootElement.GetProperty("error").GetProperty("parameter").GetString()).IsEqualTo("counter");
        }

        await Assert.That(before).IsNotEqualTo(0);
        await Assert.That(after).IsEqualTo(before);
    }

    [Test]
    public async Task GreetingAnswersAndWritesTheGreetingAndRefusesAValueThatIsNoInstanceText()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        (int status, JsonDocument greeted) = await sample.PostCommandAsync("sampleplugin.greet", "{\"counter\":\"2\"}", "target=counter:2");
        (int brokenStatus, JsonDocument broken) = await sample.PostCommandAsync("sampleplugin.greet", "{\"counter\":\"\"}", "target=counter:2");
        MessageEntry[] infos = [.. MessageReads.ReadAll(sample.Composition.Messages).Where(static message => message
            .Text == "Hello, counter 2")];

        using (greeted)
        using (broken)
        {
            await Assert.That(status).IsEqualTo(200);
            await Assert.That(greeted.RootElement.GetProperty("result").GetProperty("text").GetString()).IsEqualTo("Hello, counter 2");
            await Assert.That(brokenStatus).IsNotEqualTo(200);
            await Assert.That(broken.RootElement.GetProperty("error").GetProperty("parameter").GetString()).IsEqualTo("counter");
        }

        await Assert.That(infos.Length).IsEqualTo(1);
        await Assert.That(infos[0].Source).IsEqualTo("plugin Sample plugin");
    }
}

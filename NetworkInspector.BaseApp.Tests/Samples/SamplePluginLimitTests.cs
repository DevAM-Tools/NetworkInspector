// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Samples;

/// <summary>The sample plugin's limit <c>sampleplugin.emitTextSize</c>: an application setting that
/// <c>sampleplugin.emit</c> reads
/// through its live holder, at its default, at a set value and one above it, and off.</summary>
/// <remarks>Host effect: Contained. Each test composes the sample in process with the sample plugin copied by the
/// build, in its own
/// settings folder, and calls REST on a loopback port.</remarks>
[Category("Slow")] // Slow by design: composes the sample in process and loads a plugin.
public sealed class SamplePluginLimitTests
{
    /// <summary>The key of the limit.</summary>
    private const string _Key = "sampleplugin.emitTextSize";

    /// <summary>Starts the sample with the sample plugin and accepts the licenses (which waits until the plugin
    /// started).</summary>
    /// <param name="arguments">More arguments.</param>
    /// <returns>The running sample.</returns>
    private static async Task<InProcessSample> _StartAsync(params string[] arguments)
    {
        InProcessSample sample = await InProcessSample.StartAsync(arguments:
            ["--set", TestPluginFolders.PathsOverride(TestPluginFolders.Of("SamplePlugin")), .. arguments]);
        await sample.AcceptLicensesAsync();
        return sample;
    }

    /// <summary>Runs <c>sampleplugin.emit</c> with a text of <paramref name="length"/> letters.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="length">The length of the text.</param>
    /// <returns>The status and the answer.</returns>
    private static Task<(int Status, JsonDocument Body)> _EmitAsync(InProcessSample sample, int length) =>
        sample.PostCommandAsync("sampleplugin.emit", JsonSerializer.Serialize(new Dictionary<string, string> { ["text"] = new('a',
            length) }));

    /// <summary>The error code and message of a refused answer.</summary>
    /// <param name="body">The answer.</param>
    /// <returns>The code and the message.</returns>
    private static (string? Code, string? Message) _ErrorOf(JsonDocument body)
    {
        JsonElement error = body.RootElement.GetProperty("error");
        return (error.GetProperty("code").GetString(), error.GetProperty("message").GetString());
    }

    [Test]
    public async Task DefaultAcceptsAThousandCharactersAndRefusesOneMore()
    {
        await using InProcessSample sample = await _StartAsync();

        using JsonDocument rows = (await sample.PostCommandAsync("settings.read",
            JsonSerializer.Serialize(new Dictionary<string, string> { ["scope"] = "application", ["key"] = _Key }))).Body;
        (int atStatus, JsonDocument atBody) = await _EmitAsync(sample, 1_000);
        atBody.Dispose();
        (int overStatus, JsonDocument overBody) = await _EmitAsync(sample, 1_001);
        using (overBody)
        {
            (string? code, string? message) = _ErrorOf(overBody);
            JsonElement row = rows.RootElement.GetProperty("result").GetProperty("rows")[0];

            await Assert.That(row.GetProperty("defaultText").GetString()).IsEqualTo("1000");
            await Assert.That(row.GetProperty("owner").GetString()).IsEqualTo("Sample plugin");
            await Assert.That(atStatus).IsEqualTo(200);
            await Assert.That(overStatus).IsEqualTo(429);
            await Assert.That(code).IsEqualTo("LimitExceeded");
            await Assert.That(message).StartsWith("The text has 1001 characters. Limit: 1000");
            await Assert.That(message).Contains(_Key);
        }
    }

    [Test]
    public async Task SetValueAcceptsTextsAtTheLimitAndRefusesOneAbove()
    {
        await using InProcessSample sample = await _StartAsync();
        await sample.SetSettingAsync(_Key, "5");

        (int atStatus, JsonDocument atBody) = await _EmitAsync(sample, 5);
        atBody.Dispose();
        (int overStatus, JsonDocument overBody) = await _EmitAsync(sample, 6);
        using (overBody)
        {
            (string? code, string? message) = _ErrorOf(overBody);

            await Assert.That(atStatus).IsEqualTo(200);
            await Assert.That(overStatus).IsEqualTo(429);
            await Assert.That(code).IsEqualTo("LimitExceeded");
            await Assert.That(message).StartsWith("The text has 6 characters. Limit: 5");
            await Assert.That(message).Contains(_Key);
        }
    }

    [Test]
    public async Task OffAcceptsATextOverTheDefault()
    {
        await using InProcessSample sample = await _StartAsync("--set", _Key + "=off");

        (int status, JsonDocument body) = await _EmitAsync(sample, 5_000);
        body.Dispose();
        bool emitted = sample.Composition.Messages.Read().Any(static entry => entry.Text == new string('a', 5_000));

        await Assert.That(status).IsEqualTo(200);
        await Assert.That(emitted).IsTrue();
    }
}

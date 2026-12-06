// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Composition;

/// <summary>The limit register: one row per limit key with its threat, default, range, and posture; stable
/// output.</summary>
/// <remarks>
/// Sync: NetworkInspector.BaseApp.LimitRegisterTool/Program.cs (the catalog and the title of
/// docs/limits/base-app.md).
/// </remarks>
public sealed class LimitRegisterTests
{
    /// <summary>The title the tool writes.</summary>
    private const string _Title = "Base application limits";

    /// <summary>A pipe inside a table cell, as the register writes it.</summary>
    private const string _EscapedPipe = @"\|";

    /// <summary>The table rows of a register.</summary>
    /// <param name="text">The register.</param>
    /// <returns>The lines that start a limit row.</returns>
    private static string[] _Rows(string text) => [.. text.Split('\n').Where(static line => line.StartsWith("| `",
        StringComparison.Ordinal))];

    /// <summary>A text as a register cell holds it.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The cell text.</returns>
    private static string _AsCell(string text) => text.Replace("|", _EscapedPipe, StringComparison.Ordinal);

    /// <summary>A valid limit with chosen texts.</summary>
    /// <param name="key">The key.</param>
    /// <param name="reason">The reason text.</param>
    /// <returns>The declaration.</returns>
    private static LimitDefinition _Limit(string key, string reason = "A flood of input fills the memory.") =>
        new(key, LimitUnits.Count, 10, 1, 100, new LimitTexts("Test limit", "Limits the test input.", reason,
            "The application stays responsive.", "Smaller values refuse sooner, for example 2.", "Larger values allow more, for example 50.",
            "Without the limit a flood can exhaust the memory."));

    [Test, Property("Card", "TEST-DOC-LIMITS")]
    public async Task RegisterHasOneRowPerLimit()
    {
        string text = LimitRegister.Render(_Title, BaseAppLimits.All);
        string[] rows = _Rows(text);
        string[] keys = [.. BaseAppLimits.All.Select(static limit => limit.Key).Distinct(StringComparer.Ordinal)];

        await Assert.That(rows.Length).IsEqualTo(keys.Length);
        foreach (LimitDefinition limit in BaseAppLimits.All)
        {
            string row = rows.Single(row => row.StartsWith(Invariant($"| `{limit.Key}` |"), StringComparison.Ordinal));
            await Assert.That(row).Contains(_AsCell(limit.Texts.Reason));
            await Assert.That(row).Contains(limit.Format(limit.DefaultValue));
            await Assert.That(row).Contains(limit.FormatRange());
            await Assert.That(row).Contains(_AsCell(limit.Texts.Benefit));
        }
    }

    [Test, Property("Card", "TEST-DOC-LIMITS")]
    public async Task RenderingTwiceIsEqual() =>
        await Assert.That(LimitRegister.Render(_Title, BaseAppLimits.All)).IsEqualTo(LimitRegister.Render(_Title,
            BaseAppLimits.All));

    [Test]
    public async Task PipeIsEscaped()
    {
        string row = _Rows(LimitRegister.Render(_Title, [_Limit("test.pipe", "One | two.")])).Single();

        await Assert.That(row).Contains(Invariant($"One {_EscapedPipe} two."));
    }

    [Test]
    public async Task LineBreakCannotReachARow() =>
        // The register relies on this guarantee instead of rewriting line breaks.
        await Assert.That(() => _Limit("test.lines", "One.\nTwo.")).Throws<ArgumentException>();

    [Test]
    public async Task DuplicateKeyWrittenOnce() =>
        await Assert.That(_Rows(LimitRegister.Render(_Title, [_Limit("test.same"), _Limit("test.same")])).Length).IsEqualTo(1);

    [Test]
    public async Task EmptyListGivesHeaderOnly()
    {
        string text = LimitRegister.Render(_Title, []);

        await Assert.That(_Rows(text)).IsEmpty();
        await Assert.That(text).Contains("# Base application limits");
        await Assert.That(text).Contains("| Key | Threat | Default · range | Posture |");
    }

    [Test]
    public async Task TitleWithLineBreakThrows() =>
        await Assert.That(() => LimitRegister.Render("One\nTwo", [])).Throws<ArgumentException>();

    [Test]
    public async Task NullLimitsThrows() =>
        await Assert.That(() => LimitRegister.Render(_Title, null!)).Throws<ArgumentNullException>();

    [Test]
    public async Task LimitRegisterToolValidatesArgumentsHandlesErrorsAndWritesUtf8()
    {
        using TempFolder folder = new();
        string output = Path.Combine(folder.Path, "limits.md");
        string missingDirectory = Path.Combine(folder.Path, "missing-dir", "limits.md");

        int noArgs = NetworkInspector.BaseApp.LimitRegisterTool.Program.Main([]);
        int blankArg = NetworkInspector.BaseApp.LimitRegisterTool.Program.Main(["   "]);
        int unwritable = NetworkInspector.BaseApp.LimitRegisterTool.Program.Main([missingDirectory]);
        int ok = NetworkInspector.BaseApp.LimitRegisterTool.Program.Main([output]);
        byte[] bytes = await File.ReadAllBytesAsync(output);

        await Assert.That(noArgs).IsEqualTo(2);
        await Assert.That(blankArg).IsEqualTo(2);
        await Assert.That(unwritable).IsEqualTo(1);
        await Assert.That(ok).IsEqualTo(0);
        await Assert.That(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF).IsFalse();
        await Assert.That(Encoding.UTF8.GetString(bytes)).IsEqualTo(LimitRegister.Render(_Title, BaseAppLimits.All));
    }
}

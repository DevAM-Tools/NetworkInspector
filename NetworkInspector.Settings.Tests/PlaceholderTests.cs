// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings.Tests;

/// <summary>Tests for setting placeholder declarations, validation, read-only exposure, and persistence
/// isolation.</summary>
/// <remarks>Host effect: Contained (uses <see cref="TestRunTemp"/> for persistence tests).</remarks>
public sealed class PlaceholderTests
{
    private static string _Full(params string[] segments) =>
        OperatingSystem.IsWindows()
            ? @"C:\" + string.Join('\\', segments)
            : "/" + string.Join('/', segments);

    [Test, Property("Card", "TEST-SETTINGS-PLACEHOLDER")]
    [Property("Card", "TEST-SETTING-PLACEHOLDER")]
    public async Task SupportedFactoriesAndRegistrarRoundTripPlaceholdersAndRefuseInvalidOnes()
    {
        // All 12 supported Setting factories accept and expose Placeholder.
        Setting[] declared =
        [
            Setting.String("app.s", "S", "app", "", placeholder: "e.g. text"),
            Setting.F64("app.f", "F", "app", 1.0, placeholder: "e.g. 1.5"),
            Setting.U64("app.u", "U", "app", 1, placeholder: "e.g. 10"),
            Setting.I64("app.i", "I", "app", 1, placeholder: "e.g. -5"),
            Setting.Bytes("app.b", "B", "app", [], placeholder: "e.g. 0A1B"),
            Setting.Path("app.p", "P", "app", "", SettingPathKind.ExistingFile, placeholder: "e.g. /in.json"),
            Setting.BoolArray("app.ba", "BA", "app", [], placeholder: "e.g. true"),
            Setting.StringArray("app.sa", "SA", "app", [], placeholder: "e.g. item"),
            Setting.F64Array("app.fa", "FA", "app", [], placeholder: "e.g. 2.5"),
            Setting.U64Array("app.ua", "UA", "app", [], placeholder: "e.g. 4"),
            Setting.I64Array("app.ia", "IA", "app", [], placeholder: "e.g. -2"),
            Setting.PathArray("app.pa", "PA", "app", [], SettingPathKind.Folder, placeholder: "e.g. /out"),
        ];

        foreach (Setting setting in declared)
        {
            await Assert.That(setting.Placeholder).IsNotNull();
            await Assert.That(setting.AsReadOnlyView().Placeholder).IsEqualTo(setting.Placeholder);
        }

        await Assert.That(Setting.String("app.none", "None", "app", "").Placeholder).IsNull();

        // Matching SettingsRegistrar methods forward placeholder.
        using SettingsManager regManager = new();
        SettingsRegistrar registrar = new(regManager);
        _ = registrar.RegisterStringSetting("reg.s", "S", "reg", "", placeholder: "p-s");
        _ = registrar.RegisterF64Setting("reg.f", "F", "reg", 0, placeholder: "p-f");
        _ = registrar.RegisterU64Setting("reg.u", "U", "reg", 0, placeholder: "p-u");
        _ = registrar.RegisterI64Setting("reg.i", "I", "reg", 0, placeholder: "p-i");
        _ = registrar.RegisterBytesSetting("reg.b", "B", "reg", [], placeholder: "p-b");
        _ = registrar.RegisterBoolArraySetting("reg.ba", "BA", "reg", [], placeholder: "p-ba");
        _ = registrar.RegisterStringArraySetting("reg.sa", "SA", "reg", [], placeholder: "p-sa");
        _ = registrar.RegisterF64ArraySetting("reg.fa", "FA", "reg", [], placeholder: "p-fa");
        _ = registrar.RegisterU64ArraySetting("reg.ua", "UA", "reg", [], placeholder: "p-ua");
        _ = registrar.RegisterI64ArraySetting("reg.ia", "IA", "reg", [], placeholder: "p-ia");

        foreach (string suffix in new[] { "s", "f", "u", "i", "b", "ba", "sa", "fa", "ua", "ia" })
        {
            await Assert.That(regManager.GetSetting("reg." + suffix)!.Placeholder).IsEqualTo("p-" + suffix);
        }

        // Bool, Enum, EnumWithMetadata, and FromLimit must expose no placeholder parameter.
        foreach (string methodName in new[]
        {
            nameof(Setting.Bool),
            nameof(Setting.Enum),
            nameof(Setting.EnumWithMetadata),
            nameof(Setting.FromLimit),
        })
        {
            System.Reflection.MethodInfo method = typeof(Setting).GetMethod(methodName)!;
            await Assert.That(method.GetParameters().Any(static p =>
                p.Name?.Contains("placeholder", StringComparison.OrdinalIgnoreCase) == true)).IsFalse();
        }

        // Empty, whitespace-only, and control-character placeholders are refused naming the setting.
        foreach (string bad in new[] { "", "   ", "line1\nline2", "line1\rline2", "a\tb", "nul\0char" })
        {
            await Assert.That(() => Setting.String("app.bad", "Bad", "app", "", placeholder: bad))
                .Throws<ArgumentException>().WithMessageContaining("app.bad");
        }

        // Placeholder is never treated as a value and never persisted to disk.
        DirectoryInfo dir = TestRunTemp.CreateFolder("placeholder-save-");
        SettingsStorageLayout layout = SettingsStorageLayout.Create("test", ".lock", ".owned");
        using (SettingsManager writer = new(dir.FullName, layout))
        {
            Setting greeting = Setting.String("app.greeting", "Greeting", "app", "Hello",
                placeholder: "e.g. Hello, world");
            writer.RegisterSetting(greeting);
            greeting.SetPendingValue(SettingValue.String(string.Empty));
            writer.ApplyChanges(["app.greeting"]);
            writer.SaveChanged(["app.greeting"]);
        }

        string json = File.ReadAllText(Path.Combine(dir.FullName, "app.json"));
        await Assert.That(json).DoesNotContain("e.g. Hello, world");

        using (SettingsManager reader = new(dir.FullName, layout))
        {
            Setting greeting = Setting.String("app.greeting", "Greeting", "app", "Hello",
                placeholder: "e.g. Hello, world");
            reader.RegisterSetting(greeting);
            IReadOnlyList<SettingsLoadWarning> warnings = reader.Load();
            await Assert.That(warnings).IsEmpty();
            await Assert.That(reader.GetStringSetting("app.greeting")).IsEqualTo(string.Empty);
        }

        // PathArray placeholder does not affect path default validation.
        Setting paths = Setting.PathArray("app.paths", "Paths", "app", [_Full("plugins")], SettingPathKind.Folder,
            placeholder: "e.g. " + _Full("more"));
        await Assert.That(paths.Placeholder).IsEqualTo("e.g. " + _Full("more"));
    }
}

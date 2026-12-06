// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Composition;

/// <summary>The application identity and its rules.</summary>
internal sealed class ApplicationIdentityTests
{
    /// <summary>A valid identity.</summary>
    private static readonly ApplicationIdentity _Valid = new("Sample.App", "Sample Application", "SampleApp", "1.4.0");

    /// <summary>One broken member per row and its sentence.</summary>
    /// <returns>The rows.</returns>
    public static IEnumerable<Func<(ApplicationIdentity Identity, string Problem)>> MemberRefusals()
    {
        yield return () => (_Valid with { Name = "" }, "Name is empty.");
        yield return () => (_Valid with { Name = new string('a', 101) }, Invariant($"Name '{new string('a', 101)}' is longer than 100 characters."));
        yield return () => (_Valid with { Name = "1app" }, "Name '1app' holds a character other than letters, digits, dots, dashes, and underscores, or does not start with a letter.");
        yield return () => (_Valid with { Name = "app name" }, "Name 'app name' holds a character other than letters, digits, dots, dashes, and underscores, or does not start with a letter.");
        yield return () => (_Valid with { DisplayName = "" }, "DisplayName is empty.");
        yield return () => (_Valid with { DisplayName = new string('d', 101) }, "DisplayName is longer than 100 characters.");
        yield return () => (_Valid with { DisplayName = "Tab\there" }, "DisplayName holds a control character.");
        yield return () => (_Valid with { SettingsFolderName = "" }, "SettingsFolderName is empty.");
        yield return () => (_Valid with { SettingsFolderName = new string('f', 65) }, Invariant(
            $"SettingsFolderName '{new string('f', 65)}' is longer than 64 characters."));
        yield return () => (_Valid with { SettingsFolderName = "app." }, "SettingsFolderName 'app.' holds a character other than letters, digits, dots, dashes, and underscores, starts with another character than a letter or digit, or ends with a dot.");
        yield return () => (_Valid with { SettingsFolderName = "-app" }, "SettingsFolderName '-app' holds a character other than letters, digits, dots, dashes, and underscores, starts with another character than a letter or digit, or ends with a dot.");
        yield return () => (_Valid with { SettingsFolderName = "a/b" }, "SettingsFolderName 'a/b' holds a character other than letters, digits, dots, dashes, and underscores, starts with another character than a letter or digit, or ends with a dot.");
        yield return () => (_Valid with { SettingsFolderName = "CON" }, "SettingsFolderName 'CON' is a device name.");
        yield return () => (_Valid with { Name = null! }, "Name is empty.");
    }

    [Test]
    public async Task ValidIdentityPasses()
    {
        bool valid = _Valid.TryValidate(out string? problem);

        await Assert.That(valid).IsTrue();
        await Assert.That(problem).IsNull();
    }

    [Test]
    [MethodDataSource(nameof(MemberRefusals))]
    public async Task EachMemberRefusalNamesTheRule((ApplicationIdentity Identity, string Problem) row)
    {
        bool valid = row.Identity.TryValidate(out string? problem);

        await Assert.That(valid).IsFalse();
        await Assert.That(problem).IsEqualTo(row.Problem);
    }

    [Test]
    [Arguments("1.0", "Version is not a semantic version.")]
    [Arguments("1.0.0.0", "Version is not a semantic version.")]
    [Arguments("v1.0.0", "Version is not a semantic version.")]
    [Arguments("01.0.0", "Version is not a semantic version.")]
    [Arguments("", "Version is empty.")]
    public async Task VersionRefusalSentences(string version, string expected)
    {
        bool valid = (_Valid with { Version = version }).TryValidate(out string? problem);

        await Assert.That(valid).IsFalse();
        await Assert.That(problem).IsEqualTo(expected);
    }

    [Test]
    public async Task VersionAboveSixtyFourCharactersIsRefusedBeforeTheGrammar()
    {
        string version = "1.0.0-" + new string('a', 59);

        bool valid = (_Valid with { Version = version }).TryValidate(out string? problem);

        await Assert.That(version.Length).IsEqualTo(65);
        await Assert.That(valid).IsFalse();
        await Assert.That(problem).IsEqualTo(Invariant($"Version '{version}' is longer than 64 characters."));
    }

    [Test]
    public async Task VersionWithPreReleaseAndBuildIsAccepted()
    {
        ApplicationIdentity identity = _Valid with { Version = "1.2.3-beta.1+abc" };

        await Assert.That(identity.TryValidate(out _)).IsTrue();
        await Assert.That(identity.TryGetSemanticVersion(out SemanticVersion version)).IsTrue();
        await Assert.That(version.ToString()).IsEqualTo("1.2.3-beta.1");
    }

    [Test]
    public async Task InformationalVersionBuildSuffixIsCut()
    {
        await Assert.That(ApplicationIdentity.VersionFrom("1.4.0+9f3c2a1", null)).IsEqualTo("1.4.0");
        await Assert.That(ApplicationIdentity.VersionFrom(null, new Version(2, 0, 1, 0))).IsEqualTo("2.0.1");
        await Assert.That(ApplicationIdentity.VersionFrom(null, new Version(2, 0))).IsEqualTo("2.0.0");
        await Assert.That(ApplicationIdentity.VersionFrom(null, null)).IsEqualTo("0.0.0");
    }

    [Test]
    public async Task TryGetSemanticVersionMatchesValidation()
    {
        ApplicationIdentity broken = _Valid with { Version = "1.0" };

        await Assert.That(_Valid.TryGetSemanticVersion(out SemanticVersion valid)).IsTrue();
        await Assert.That(valid.ToString()).IsEqualTo("1.4.0");
        await Assert.That(broken.TryGetSemanticVersion(out _)).IsFalse();
        await Assert.That(broken.TryValidate(out _)).IsFalse();
    }

    [Test]
    public async Task FromEntryAssemblyAndDefaultFolderUseTheirSources()
    {
        ApplicationIdentity identity = ApplicationIdentity.FromEntryAssembly("Sample.App", "Sample Application", "SampleApp");

        await Assert.That(identity.Version).IsNotEmpty();
        await Assert.That(identity.Version).DoesNotContain("+");
        await Assert.That(identity.DefaultSettingsFolder()).EndsWith(Path.DirectorySeparatorChar + "SampleApp");
        await Assert.That(ApplicationIdentity.AttachFolderName).IsEqualTo("run");
    }
}

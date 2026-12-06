// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Tests;

/// <summary>The version of <c>ni</c> that plugin host requirements are checked against.</summary>
internal sealed class CliHostVersionTests
{
    [Test]
    public async Task ReadsTheInformationalVersionWithoutBuildMetadata()
    {
        string informational = Expect.NotNull(System.Reflection.CustomAttributeExtensions
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(CliHostVersion)
                .Assembly))
            .InformationalVersion;
        int plus = informational.IndexOf('+', StringComparison.Ordinal);
        string expected = plus < 0
            ? informational
            : informational[..plus];

        await Assert.That(CliHostVersion.Read().ToString()).IsEqualTo(expected);
    }

    [Test]
    public async Task TheValueIsTheVersionOfTheBuild()
    {
        Version assembly = Expect.NotNull(typeof(CliHostVersion).Assembly.GetName().Version);

        SemanticVersion version = CliHostVersion.Read();

        string expected = Invariant($"{assembly.Major}.{assembly.Minor}.{assembly.Build}");
        await Assert.That(Invariant($"{version.Major}.{version.Minor}.{version.Patch}")).IsEqualTo(expected);
    }
}

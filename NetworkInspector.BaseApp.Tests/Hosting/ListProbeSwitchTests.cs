// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>The list probe switch of the web registrations: off by default, set in code before the build, fixed by
/// it.</summary>
public sealed class ListProbeSwitchTests
{
    [Test]
    public async Task ProbesAreOffByDefault() => await Assert.That(new WebRegistrations().ListProbes).IsFalse();

    [Test]
    public async Task ProbesTurnOnAndOffBeforeTheFreeze()
    {
        WebRegistrations web = new();

        web.ListProbes = true;
        bool on = web.ListProbes;
        web.ListProbes = false;

        await Assert.That(on).IsTrue();
        await Assert.That(web.ListProbes).IsFalse();
    }

    [Test]
    public async Task ProbesAreFixedAfterTheBuild()
    {
        DirectoryInfo folder = TestRunTemp.CreateFolder("ni-probes-");
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["--settings-path", folder.FullName, "--no-browser"],
            SampleApplication.CreateIdentity());
        builder.Web.ListProbes = true;
        _ = builder.Build();

        InvalidOperationException? refused = null;
        try
        {
            builder.Web.ListProbes = false;
        }
        catch (InvalidOperationException exception)
        {
            refused = exception;
        }

        await Assert.That(refused?.Message).IsEqualTo("The list probes are fixed when the application is built: Build() ran.");
        await Assert.That(builder.Web.ListProbes).IsTrue();
    }
}

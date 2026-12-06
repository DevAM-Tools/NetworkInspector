// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.UserSettings;

/// <summary>The scope text forms and the declarations' checks.</summary>
public sealed class SettingScopeIdTests
{
    [Test]
    [Arguments("application", "application", null)]
    [Arguments("profile", "profile", null)]
    [Arguments("counter:1", "counter", "1")]
    public async Task ParsesTheThreeForms(string text, string kind, string? instance)
    {
        await Assert.That(SettingScopeId.TryParse(text, out SettingScopeId scope, out string? problem)).IsTrue();
        await Assert.That(problem).IsNull();
        await Assert.That(scope).IsEqualTo(new SettingScopeId(kind, instance));
        await Assert.That(scope.ToString()).IsEqualTo(text);
    }

    [Test]
    [Arguments("")]
    [Arguments("Application")]
    [Arguments("counter")]
    [Arguments("counter:")]
    [Arguments("a:b:c")]
    public async Task RefusesOtherTexts(string text)
    {
        await Assert.That(SettingScopeId.TryParse(text, out _, out string? problem)).IsFalse();
        await Assert.That(problem).IsEqualTo(Invariant($"Scope '{text}' is not application, profile, or kind:instance."));
    }

    [Test]
    public async Task OnlyApplicationAndProfileArePersisted()
    {
        await Assert.That(SettingScopeId.Application.IsPersisted).IsTrue();
        await Assert.That(SettingScopeId.Profile.IsPersisted).IsTrue();
        await Assert.That(SettingScopeId.Of(new TargetInstanceId("counter", "1")).IsPersisted).IsFalse();
    }
}

/// <summary>The checks of <see cref="SettingsDeclarations"/>.</summary>
public sealed class SettingsDeclarationsTests
{
    [Test]
    public async Task UnknownScopeKindRefused()
    {
        SettingsDeclarations declarations = new();
        ArgumentException? refused = Assert.Throws<ArgumentException>(() =>
            declarations.Add(new SettingScopeId("counter", null), "Test", static _ => { }));
        await Assert.That(refused?.Message).Contains("The setting scope kind counter is not declared");
        ArgumentException? instance = Assert.Throws<ArgumentException>(() =>
            declarations.Add(new SettingScopeId("profile", "1"), "Test", static _ => { }));
        await Assert.That(instance).IsNotNull();
    }

    [Test]
    [Category("Slow")] // Slow by design: starts the core once.
    public async Task ScopeKindMustBeTargetKind()
    {
        using TempFolder folder = new();
        CoreStartResult start = await TestComposition.StartAsync(folder.Path, static builder => builder.Settings
            .AddScopeKind("counter", "Test"));
        await Assert.That(start.ExitCode).IsEqualTo(1);
        await Assert.That(start.Problem).IsEqualTo("The setting scope kind counter is no target kind; add it with Commands.AddTargetKind.");
    }

    [Test]
    public async Task FrozenDeclarationsRefuseAdditions()
    {
        SettingsDeclarations declarations = new();
        _ = declarations.TryFreeze([], out _);
        _ = Assert.Throws<InvalidOperationException>(() => declarations.Add(SettingScopeId.Application, "Test", static _ =>
            { }));
        await Assert.That(declarations.Of(SettingScopeId.Application).Length).IsEqualTo(0);
    }
}

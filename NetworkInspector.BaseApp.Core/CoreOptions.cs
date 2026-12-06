// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core;

/// <summary>How the application runs: what the person sees and which parts the start composes.</summary>
public enum StartMode : byte
{
    /// <summary>A browser window on the local web host.</summary>
    Web,

    /// <summary>A desktop window that hosts the web UI.</summary>
    Desktop,

    /// <summary>No window: the agent surface only.</summary>
    NoUi,

    /// <summary>A one-shot command-line verb that composes what it needs and ends.</summary>
    Tool,
}

/// <summary>The options of one application run, taken from the command line before the core is composed.</summary>
/// <param name="Identity">Who the application is; checked by <see cref="CoreBuilder.BuildAsync"/>.</param>
/// <param name="Mode">How the application runs.</param>
/// <param name="SettingsPath">The settings folder of this run, or <see langword="null"/> for the platform default
/// (<see cref="SettingsManagerFactory.ResolvePath"/> of the layout); a relative path is made absolute against the
/// working
/// directory at build.</param>
/// <param name="Profile">The profile to open, or <see langword="null"/> for the remembered one.</param>
/// <param name="RunOverrides">The <c>--set key=value</c> values of this run in command-line order; never saved.</param>
/// <param name="AcceptLicensesHash">The license hash a person accepted on the command line, or
/// <see langword="null"/>.</param>
/// <seealso cref="RunOverride"/>
public sealed record CoreOptions(ApplicationIdentity Identity, StartMode Mode, string? SettingsPath, string? Profile,
    IReadOnlyList<RunOverride> RunOverrides, string? AcceptLicensesHash);

/// <summary>One <c>--set key=value</c> of the command line: a setting value for this run only, never saved.</summary>
/// <param name="Key">The setting key.</param>
/// <param name="ValueText">The value in the text form of the setting (for a limit: a number with a unit, or
/// <c>off</c>).</param>
public sealed record RunOverride(string Key, string ValueText);

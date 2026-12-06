// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>The four settings only the web package declares and reads: <c>app.port</c>, <c>app.portAuto</c>,
/// <c>access.requireToken</c>,
/// <c>log.level</c>.</summary>
/// <remarks>Stateless; thread-safe. The groups <c>app</c>, <c>access</c>, and <c>log</c> exist already (core registers
/// every group
/// of its table first).</remarks>
internal static class WebSettings
{
    /// <summary>The preferred port.</summary>
    internal const string Port = "app.port";

    /// <summary>Whether the system picks a free port at each start; <see cref="Port"/> is then ignored.</summary>
    /// <remarks>
    /// Sync: NetworkInspector.BaseApp/README.md § Start options (<c>app.portAuto</c> and <c>--port auto</c>).
    /// </remarks>
    internal const string PortAuto = "app.portAuto";

    /// <summary>Whether every HTTP request needs the access token.</summary>
    internal const string RequireToken = "access.requireToken";

    /// <summary>The level of diagnostic logging.</summary>
    internal const string LogLevel = "log.level";

    /// <summary>The choices of <see cref="LogLevel"/>.</summary>
    private static readonly (string Name, ulong Value)[] _Levels = [("off", 0), ("error", 1), ("warning", 2), ("information", 3), ("debug", 4)];

    /// <summary>Declares the four settings in the application scope.</summary>
    /// <param name="declarations">The declarations of the builder.</param>
    /// <param name="defaultPort">The application's preferred port.</param>
    public static void Declare(SettingsDeclarations declarations, int defaultPort)
    {
        ArgumentNullException.ThrowIfNull(declarations);
        declarations.Add(SettingScopeId.Application, WebMessages.Owner, registrar =>
        {
            _ = registrar.RegisterSetting(Setting.I64(Port, "Port", "app", defaultPort, 1024, 65535,
                "The preferred port on 127.0.0.1; a taken port falls back to a free one. Ignored while app.portAuto is on. Read at start.",
                SettingActivation.Restart, placeholder: "e.g. 5000"));

            // A switch of its own, not a special value of app.port: the stored number stays a plain port in its range,
            // so turning the
            // switch off brings the stored port back, and the settings package needs no "auto" value form.
            _ = registrar.RegisterSetting(Setting.Bool(PortAuto, "Pick a free port at each start", "app", false,
                "The system picks a free port on 127.0.0.1 at each start; app.port is then ignored. Read at start.", SettingActivation.Restart));
            _ = registrar.RegisterSetting(Setting.Bool(RequireToken, "Require access token", "access", false,
                "Every HTTP request needs the access token printed on standard output.", SettingActivation.Immediate));
            _ = registrar.RegisterSetting(Setting.Enum(LogLevel, "Diagnostic log level", "log", 2, _Levels,
                "The lowest level of diagnostic lines written to the log file.", SettingActivation.Immediate));
        });
    }

    /// <summary>The preferred port of the run.</summary>
    /// <param name="composition">The composition.</param>
    /// <param name="defaultPort">The fallback when the setting cannot be read.</param>
    /// <returns>The port.</returns>
    public static int ReadPort(CoreComposition composition, int defaultPort) =>
        (int)(composition.Settings.View(SettingScopeId.Application).GetI64Setting(Port) ?? defaultPort);

    /// <summary>Whether the system picks the port of the run (<c>app.portAuto</c>).</summary>
    /// <param name="composition">The composition.</param>
    /// <returns><see langword="true"/> when the switch is on; <see langword="false"/> when it is off or cannot be
    /// read.</returns>
    public static bool ReadPortAuto(CoreComposition composition) =>
        composition.Settings.View(SettingScopeId.Application).GetBoolSetting(PortAuto) == true;

    /// <summary>Whether the token is required now.</summary>
    /// <param name="composition">The composition.</param>
    /// <returns><see langword="true"/> when required.</returns>
    public static bool ReadRequireToken(CoreComposition composition) =>
        composition.Settings.View(SettingScopeId.Application).GetBoolSetting(RequireToken) == true;

    /// <summary>The diagnostic level now.</summary>
    /// <param name="composition">The composition.</param>
    /// <returns>The level.</returns>
    public static Microsoft.Extensions.Logging.LogLevel ReadLogLevel(CoreComposition composition) =>
        BaseLoggerProvider.LevelOf(composition.Settings.View(SettingScopeId.Application).GetEnumSetting(LogLevel)
            ?.Name);
}

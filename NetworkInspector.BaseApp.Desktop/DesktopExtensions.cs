// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>Turns on the desktop window of an application on the base: with <c>--desktop</c> the application shows its
/// UI in an Avalonia
/// window with the operating system's WebView instead of the default browser.</summary>
/// <remarks>Thread safety: call while building, on the building thread, before
/// <see cref="BaseApplicationBuilder.Build"/>.
/// Architecture: docs/architecture.md § BaseApp.Desktop.
/// Sync: NetworkInspector.BaseApp.Desktop/README.md § Quickstart.
/// </remarks>
/// <seealso cref="IDesktopShell"/>
public static class DesktopExtensions
{
    /// <summary>The logger category of the desktop window.</summary>
    internal const string LogCategory = "NetworkInspector.BaseApp.Desktop";

    /// <summary>Registers the desktop window as the application's desktop shell.</summary>
    /// <param name="builder">The application builder; not built yet.</param>
    /// <returns><paramref name="builder"/>, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <example>
    /// <code>
    /// BaseApplicationBuilder builder = BaseApplication.CreateBuilder(args, identity);
    /// builder.UseDesktop();
    /// return await builder.Build().RunAsync();
    /// </code>
    /// </example>
    public static BaseApplicationBuilder UseDesktop(this BaseApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // One shell per process: TryAdd keeps the first registration, so a second call changes nothing.
        ApplicationIdentity identity = builder.Identity;
        // An opener the application registered replaces the default handler for external addresses (IExternalOpener).
        // The windows run
        // on Avalonia's detected platform with the operating system's WebView, and read the live ui.clipboardReadSize
        // ceiling so
        // oversized clipboards are rejected before JSON serialization into WebView script memory.
        builder.Services.TryAddSingleton<IDesktopShell>(services =>
        {
            CoreComposition? composition = services.GetService<CoreComposition>();
            Limit? clipboardLimit = composition?.Settings.View(SettingScopeId.Application).GetLiveLimit(BaseAppLimits
                .UiClipboardReadSize.Key);
            Func<long>? readByteCeiling = clipboardLimit is not null
                ? () => clipboardLimit.Ceiling
                : null;
            return new DesktopShell(identity,
                services.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory), services
                    .GetService<IExternalOpener>(),
                new AvaloniaDesktopPlatform(), readByteCeiling);
        });
        return builder;
    }
}

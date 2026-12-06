// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>What a run touches outside the process logic: console, browser, time, port choice; tests replace each.
/// Immutable.</summary>
/// <param name="Output">Standard output: the token line when the check is on, then the address line.</param>
/// <param name="Error">Standard error: one sentence per problem.</param>
/// <param name="Input">Standard input.</param>
/// <param name="Browser">Opens the start address.</param>
/// <param name="Time">Clock and timers of start links and agent limits.</param>
/// <param name="OwnsProcess">True for a real process: listens to Ctrl+C and SIGTERM.</param>
/// <param name="PortOverride">0 in tests (system-chosen port, no fallback message); null in a real process.</param>
/// <param name="ListenAddress">The address Kestrel binds; loopback except in the bind-failure test.</param>
/// <param name="Started">Called once the host listens, with the address and the composition (tests only).</param>
/// <param name="StdioIn">The protocol input of an in-process <c>--mcp-stdio</c> test; null for the process (standard
/// input).</param>
/// <param name="StdioOut">The protocol output of an in-process <c>--mcp-stdio</c> test; null for the process (standard
/// output).</param>
/// <param name="ApplicationName">The application name of the web host: the static web assets manifests
/// (<c>{name}.staticwebassets.*.json</c>) and the scoped CSS bundle are named after it; null for the entry assembly (a
/// real
/// process). The in-process UI tests pass the sample's assembly name, so they serve exactly the sample's
/// assets.</param>
/// <param name="AttachFolder">Test seam: overrides the folder where attach records are written and searched; null for
/// the identity's default attach folder.</param>
internal sealed record HostSeams(TextWriter Output, TextWriter Error, TextReader Input, IBrowserLauncher Browser,
    TimeProvider Time,
    bool OwnsProcess, int? PortOverride, IPAddress ListenAddress, Action<RunningApp>? Started, Stream? StdioIn = null,
        Stream? StdioOut = null,
    string? ApplicationName = null,
    string? AttachFolder = null)
{
    /// <summary>Builds the seams of a real process: sets the UTF-8 console encodings first, then reads Console.Out,
    /// Error, and In.</summary>
    /// <returns>The seams.</returns>
    /// <remarks>Why this order: setting the console encodings replaces the cached console writers for later reads,
    /// while a writer
    /// captured earlier keeps the old encoding (on Windows the OEM code page), which garbles the address line, a
    /// display name, and
    /// every sentence on Error. Call once, at the start of the run, from the Main thread.</remarks>
    public static HostSeams ForProcess()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.InputEncoding = Encoding.UTF8;
        return new HostSeams(Console.Out, Console.Error, Console.In, SystemBrowserLauncher.Instance, TimeProvider
            .System, OwnsProcess: true,
            PortOverride: null, IPAddress.Loopback, Started: null);
    }
}

/// <summary>A running host as the in-process tests and the desktop run see it. Immutable.</summary>
/// <param name="Address">The root address.</param>
/// <param name="Composition">The composition.</param>
/// <param name="Services">The host's services.</param>
/// <param name="Stop">The stop of the run.</param>
/// <param name="IssueEntryAddress">Returns a new entry address (the root, or a start link with a one-time key, never
/// the token, when the
/// check is on). The desktop window takes its own, so the printed link stays usable; the window keeps its entry through
/// the session
/// cookie, which is worthless after a restart.</param>
internal sealed record RunningApp(Uri Address, CoreComposition Composition, IServiceProvider Services, AppStop Stop,
    Func<Uri> IssueEntryAddress);

/// <summary>Opens an address in the user's browser.</summary>
internal interface IBrowserLauncher
{
    /// <summary>Opens the address.</summary>
    /// <param name="address">The address.</param>
    /// <param name="problem">Why it could not be opened.</param>
    /// <returns><see langword="true"/> when the browser was started.</returns>
    bool TryOpen(Uri address, [NotNullWhen(false)] out string? problem);
}

/// <summary>The system's default browser. Stateless; thread-safe.</summary>
/// <remarks>Security: the address is passed as one argument, never as a shell string (Windows uses the shell
/// association of the URL
/// itself).</remarks>
internal sealed class SystemBrowserLauncher : IBrowserLauncher
{
    /// <summary>The one instance.</summary>
    public static SystemBrowserLauncher Instance { get; } = new();

    /// <inheritdoc/>
    public bool TryOpen(Uri address, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(address);
        try
        {
            ProcessStartInfo start = OperatingSystem.IsWindows()
                ? new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true }
                : new ProcessStartInfo(OperatingSystem.IsMacOS() ? "open" : "xdg-open") { UseShellExecute = false };
            if (!OperatingSystem.IsWindows())
            {
                start.ArgumentList.Add(address.AbsoluteUri);
            }

            using Process? process = Process.Start(start);
            problem = null;
            return true;
        }
        catch (Exception exception) when (exception is System.ComponentModel
            .Win32Exception or InvalidOperationException)
        {
            problem = exception.Message;
            return false;
        }
    }
}

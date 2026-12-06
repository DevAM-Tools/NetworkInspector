// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>A command-line verb run in process through <c>BaseApp.RunAsync</c> with string writers and a given standard
/// input.</summary>
/// <remarks>A verb on the settings folder of a running in-process host attaches to it through the host's record, as a
/// process
/// would. Stateless.</remarks>
internal static class InProcessVerb
{
    /// <summary>Runs one verb.</summary>
    /// <param name="settingsPath">The settings folder.</param>
    /// <param name="input">Standard input, or null (empty).</param>
    /// <param name="arguments">The verb and its options (without --settings-path).</param>
    /// <returns>The exit code, standard output, and standard error.</returns>
    public static async Task<ProcessResult> RunAsync(string settingsPath, TextReader? input, params string[] arguments)
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder([.. arguments, "--settings-path", settingsPath],
            SampleApplication.CreateIdentity());
        SampleApplication.Configure(builder);
        builder.Core.ApplicationInventory = static () =>
            typeof(SampleApplication).Assembly.GetManifestResourceStream(NetworkInspector.Licensing.LicenseInventory
                .ResourceName);
        BaseApp app = builder.Build();
        StringWriter output = new();
        StringWriter error = new();
        HostSeams seams = new(output, error, input ?? TextReader.Null, new NoBrowser(), TimeProvider.System,
            OwnsProcess: false, PortOverride: 0,
            IPAddress.Loopback, Started: null);
        int exit = await app.RunAsync(seams, CancellationToken.None);
        return new ProcessResult(exit, output.ToString(), error.ToString());
    }
}

/// <summary>A reader that fails every read: proves that a call never reads standard input.</summary>
internal sealed class ThrowingReader : TextReader
{
    /// <inheritdoc/>
    public override int Read() => throw new InvalidOperationException("Standard input must not be read.");

    /// <inheritdoc/>
    public override int Read(Span<char> buffer) => throw new InvalidOperationException("Standard input must not be read.");

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("Standard input must not be read.");

    /// <inheritdoc/>
    public override string? ReadLine() => throw new InvalidOperationException("Standard input must not be read.");
}

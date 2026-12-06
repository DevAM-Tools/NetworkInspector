// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Tests;

/// <summary>
/// End-to-end coverage for the <c>--filter</c> option of <see cref="ConvertCommand"/> and
/// <see cref="ExportCommand"/>, plus the shared <see cref="CliFilter"/> helpers.
/// </summary>
internal sealed class FilterOptionTests
{
    #region CliFilter

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    public async Task BlankExpressionKeepsTheUnfilteredRun(string? expression)
    {
        using Stack stack = _BuildStack();
        await Assert.That(CliRunFilter.TryCompile(expression, stack, TextWriter.Null, out CliRunFilter? filter))
            .IsTrue();
        await Assert.That(filter).IsNull();
    }

    [Test]
    public async Task ARealExpressionCreatesARunFilter()
    {
        using Stack stack = _BuildStack();
        await Assert.That(CliRunFilter.TryCompile("udp", stack, TextWriter.Null, out CliRunFilter? filter)).IsTrue();
        await Assert.That(filter).IsNotNull();
    }

    [Test]
    public async Task TryCompile_ValidExpression_ProducesFilter()
    {
        using Stack stack = _BuildStack();

        bool compiled = CliFilter.TryCompile("udp", stack, TextWriter.Null, out IFilter? filter);

        await Assert.That(compiled).IsTrue();
        await Assert.That(filter!.Expression).IsEqualTo("udp");
    }

    [Test]
    public async Task TryCompile_UnknownField_Fails()
    {
        using Stack stack = _BuildStack();

        StringWriter error = new();

        bool compiled = CliFilter.TryCompile("nosuch.field == 1", stack, error, out IFilter? filter);

        await Assert.That(compiled).IsFalse();
        await Assert.That(filter).IsNull();
        await Assert.That(error.ToString()).StartsWith("Error: invalid --filter expression:");
    }

    [Test]
    public async Task TryMatch_MatchingPacket_ReportsMatch()
    {
        using Stack stack = _BuildStack();
        PacketIndex index = new(stack);
        Packet packet = _ParseOneIndexedFrame(stack, index, packetId: 0);
        _ = CliFilter.TryCompile("udp", stack, TextWriter.Null, out IFilter? filter);

        bool decided = CliFilter.TryMatch(filter!, packet, index, TextWriter.Null, out bool matched);

        await Assert.That(decided).IsTrue();
        await Assert.That(matched).IsTrue();
    }

    [Test]
    public async Task TryMatch_PoisonedFilter_ReportsFailure()
    {
        using Stack stack = _BuildStack();
        PacketIndex index = new(stack);
        _ = CliFilter.TryCompile("flank(ip.ttl, changed, within: 1s)", stack, TextWriter.Null, out IFilter? filter);

        // Dense first parses (0 then 1); evaluating 1 then 0 poisons a stateful filter.
        _ = _ParseOneIndexedFrame(stack, index, packetId: 0);
        _ = filter!.TryIsMatch(_ParseOneIndexedFrame(stack, index, packetId: 1), index, out _, out _);
        StringWriter error = new();
        bool decided = CliFilter.TryMatch(filter, _ParseOneIndexedFrame(stack, index, packetId: 0), index, error,
            out bool matched);

        await Assert.That(decided).IsFalse();
        await Assert.That(matched).IsFalse();
        await Assert.That(error.ToString()).Contains("filter evaluation failed");
    }

    #endregion

    #region Convert

    [Test]
    public async Task Convert_FilterMatchingEverything_WritesOutput()
    {
        string path = _TempPath("pcapng");
        try
        {
            int code = await CliRun.ConvertAsync([
                "random:count=5,mode=udp4",
                "-o", path,
                "--filter", "udp",
            ]);

            await Assert.That(code).IsEqualTo((int)ExitCode.Success);
            await Assert.That(File.Exists(path)).IsTrue();
        }
        finally
        {
            _Delete(path);
        }
    }

    [Test]
    [Arguments("filter.terms", "1", "root && udp")]
    [Arguments("filter.maxExpressionLength", "3", "    ")]
    public async Task ConvertUsesStoredFilterLimitsAndHonorsTheRunOverride(string key, string value, string expression)
    {
        using CliSandbox sandbox = new();
        string output = Path.Combine(sandbox.Base, "filtered.pcapng");
        CliResult stored = await sandbox.RunAsync("settings", "set", key, value);
        await Assert.That(stored.Exit).IsEqualTo(0);
        string[] args = ["convert", "random:count=1,mode=udp4", "-o", output, "--filter", expression];
        CliResult restricted = await sandbox.RunAsync(args);
        await Assert.That(restricted.Exit).IsEqualTo((int)ExitCode.ArgumentError);
        await Assert.That(restricted.ErrorMessages.Any(message => message.Contains("--set " + key, StringComparison.Ordinal)))
            .IsTrue();
        CliResult allowed = await sandbox.RunAsync([.. args, "--set", key + "=off"]);
        await Assert.That(allowed.Exit).IsEqualTo(0);
        await Assert.That(File.Exists(output)).IsTrue();
    }

    [Test]
    [Arguments("tcp")]
    [Arguments("!root")]
    [Arguments("false")]
    public async Task Convert_FilterMatchingNothing_WritesNoOutput(string expression)
    {
        string path = _TempPath("pcapng");
        try
        {
            int code = await CliRun.ConvertAsync([
                "random:count=5,mode=udp4",
                "-o", path,
                "--filter", expression,
            ]);

            await Assert.That(code).IsEqualTo((int)ExitCode.Success);
            await Assert.That(File.Exists(path)).IsFalse();
        }
        finally
        {
            _Delete(path);
        }
    }

    [Test]
    public async Task Convert_BlankFilter_StaysOnTheFramePath()
    {
        string path = _TempPath("pcapng");
        try
        {
            int code = await CliRun.ConvertAsync([
                "random:count=5,mode=udp4",
                "-o", path,
                "--filter", "   ",
            ]);

            await Assert.That(code).IsEqualTo((int)ExitCode.Success);
            await Assert.That(File.Exists(path)).IsTrue();
        }
        finally
        {
            _Delete(path);
        }
    }

    [Test]
    public async Task Convert_InvalidFilter_ReturnsArgumentError()
    {
        string path = _TempPath("pcapng");
        try
        {
            int code = await CliRun.ConvertAsync([
                "random:count=5,mode=udp4",
                "-o", path,
                "--filter", "nosuch.field == 1",
            ]);

            await Assert.That(code).IsEqualTo((int)ExitCode.ArgumentError);
            await Assert.That(File.Exists(path)).IsFalse();
        }
        finally
        {
            _Delete(path);
        }
    }

    [Test]
    public async Task Convert_MissingFilterValue_ReturnsArgumentError()
    {
        int code = await CliRun.ConvertAsync(["random:count=1,mode=udp4", "-o", "out.pcapng", "--filter"]);

        await Assert.That(code).IsEqualTo((int)ExitCode.ArgumentError);
    }

    #endregion

    #region Export

    [Test]
    public async Task Export_FilterMatchingEverything_WritesOutput()
    {
        string path = _TempPath("json");
        try
        {
            int code = await CliRun.ExportAsync([
                "random:count=5,mode=udp4",
                "-f", "json:style=compact",
                "-o", path,
                "--filter", "udp",
            ]);

            await Assert.That(code).IsEqualTo((int)ExitCode.Success);
            await Assert.That(File.Exists(path)).IsTrue();
        }
        finally
        {
            _Delete(path);
        }
    }

    [Test]
    public async Task Export_FilterMatchingNothing_WritesNoOutput()
    {
        string path = _TempPath("json");
        try
        {
            int code = await CliRun.ExportAsync([
                "random:count=5,mode=udp4",
                "-f", "json:style=compact",
                "-o", path,
                "--filter", "tcp",
            ]);

            await Assert.That(code).IsEqualTo((int)ExitCode.Success);
            await Assert.That(File.Exists(path)).IsFalse();
        }
        finally
        {
            _Delete(path);
        }
    }

    [Test]
    public async Task Export_InvalidFilter_ReturnsArgumentError()
    {
        string path = _TempPath("json");
        try
        {
            int code = await CliRun.ExportAsync([
                "random:count=5,mode=udp4",
                "-f", "json:style=compact",
                "-o", path,
                "--filter", "udp.dstport ==",
            ]);

            await Assert.That(code).IsEqualTo((int)ExitCode.ArgumentError);
            await Assert.That(File.Exists(path)).IsFalse();
        }
        finally
        {
            _Delete(path);
        }
    }

    [Test]
    public async Task Export_MissingFilterValue_ReturnsArgumentError()
    {
        int code = await CliRun.ExportAsync([
            "random:count=1,mode=udp4",
            "-f", "json",
            "-o", "out.json",
            "--filter",
        ]);

        await Assert.That(code).IsEqualTo((int)ExitCode.ArgumentError);
    }

    #endregion

    #region Helpers

    /// <summary>Builds a stack with all standard protocols; the caller disposes it.</summary>
    private static Stack _BuildStack()
    {
#pragma warning disable CA2000 // The caller disposes the stack, which owns this manager.
        StackBuilder stackBuilder = new(new SettingsManager(), new FrameInterfaceRegistry());
#pragma warning restore CA2000
        stackBuilder.RegisterStandardProtocols();
        return stackBuilder.Build();
    }

    /// <summary>Parses a single synthetic UDP/IPv4 frame on the given stack.</summary>
    private static Packet _ParseOneRandomFrame(Stack stack, int packetId)
    {
        FrameInterfaceRegistry registry = stack.FrameInterfaceRegistry;
        using RandomFrameSource source = new(count: 1, seed: 7, mode: RandomFrameMode.UdpIPv4);
        source.Start(registry.RegisterSource(source), registry);
        Frame frame = source.NextFrame()!.Value;
        ParseOptions options = new();
        PacketId id = packetId;
        if (!Packet.TryParse(id, stack, frame, in options, out Packet? packet, out ParseFailure failure)
            || packet is null)
        {
            throw new InvalidOperationException(failure.ToString());
        }

        return packet;
    }

    /// <summary>Parses a frame into the live <paramref name="index"/> used by CLI filter eval.</summary>
    private static Packet _ParseOneIndexedFrame(Stack stack, PacketIndex index, int packetId)
    {
        FrameInterfaceRegistry registry = stack.FrameInterfaceRegistry;
        using RandomFrameSource source = new(count: 1, seed: 7, mode: RandomFrameMode.UdpIPv4);
        source.Start(registry.RegisterSource(source), registry);
        Frame frame = source.NextFrame()!.Value;
        ParseOptions options = new(index: index);
        PacketId id = packetId;
        if (!Packet.TryParse(id, stack, frame, in options, out Packet? packet, out ParseFailure failure)
            || packet is null)
        {
            throw new InvalidOperationException(failure.ToString());
        }

        return packet;
    }

    /// <summary>A unique path in the temp directory with the given extension.</summary>
    private static string _TempPath(string extension) =>
        Path.Combine(TestRunTemp.Root, Invariant($"ni-filter-{Guid.NewGuid():N}.{extension}"));

    /// <summary>Removes a temporary output file if the command created one.</summary>
    private static void _Delete(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    #endregion
}

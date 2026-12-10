// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live;

/// <summary>Trust-boundary limits declared by <c>NetworkInspector.Sources.Live</c>. Stateless; thread-safe.</summary>
/// <remarks>Architecture: <c>docs/architecture.md</c> § Sources.Live. Register: <c>docs/limits/live.md</c>.</remarks>
/// <seealso cref="LiveSourceOptions"/>
public static class LiveLimits
{
    #region Limit definitions

    /// <summary>Maximum captured bytes copied per live packet (<c>live.snapLength</c>, default 256 KiB, range 64 B to
    /// 16 MiB).</summary>
    /// <remarks>
    /// Limit record: 262,144 bytes (256 KiB), range 64 B to 16 MiB, <c>off</c> allowed · threat: oversized offloaded
    /// segments or corrupted driver packet headers demanding multi-megabyte allocations per frame · INPUT,
    /// configurable via settings file, <c>ni settings set</c>, <c>--set</c>, and
    /// <see cref="LiveSourceOptions.SnapLength"/> ·
    /// secure by default: matches <c>PcapConstants.DefaultSnapLength</c> (256 KiB, covering TSO/GRO/USBPcap bursts).
    /// </remarks>
    public static LimitDefinition SnapLength { get; } = new(
        "live.snapLength",
        LimitUnits.Bytes,
        defaultValue: 262_144,
        minimum: 64,
        maximum: 16L << 20,
        new LimitTexts(
            Title: "Live capture snapshot length",
            Description: "The largest number of bytes the kernel copies per live packet; a longer packet is delivered cut and counted, "
                + "and a header reporting more captured bytes is skipped and reported.",
            Reason: "Offloaded segments and USB captures exceed 1,518 bytes, while an unbounded or corrupted capture length could copy megabytes per packet.",
            Benefit: "Packets up to 256 KiB are captured in full while oversized or damaged driver records cannot exhaust memory.",
            SmallerValues: "Truncates large offloaded frames in the kernel: 1518 cuts TCP segmentation offload bursts above standard Ethernet MTU.",
            LargerValues: "Allows larger specialised captures at higher buffer cost: 4 MiB keeps huge USBPcap transfers whole.",
            OffEffect: "Requests a 16 MiB (16777216-byte) snapshot from libpcap and disables the user-space ceiling up to 2147483647 bytes."));

    /// <summary>OS kernel ring-buffer size per open live capture (<c>live.kernelBufferSize</c>, default 64 MiB, range 1
    /// MiB to 2 GiB - 1).</summary>
    /// <remarks>
    /// Limit record: 67,108,864 bytes (64 MiB), range 1 MiB to 2,147,483,647 B, <c>off</c> allowed · threat: unbounded
    /// kernel capture ring buffers pinning excessive non-paged OS memory · RESOURCE, configurable via all settings
    /// front ends
    /// and <see cref="LiveSourceOptions.KernelBufferSize"/> · secure by default: absorbs ~540 ms of 1 Gbps bursts on an
    /// 8-core / 16 GB reference machine.
    /// </remarks>
    public static LimitDefinition KernelBufferSize { get; } = new(
        "live.kernelBufferSize",
        LimitUnits.Bytes,
        defaultValue: 64L << 20,
        minimum: 1L << 20,
        maximum: int.MaxValue,
        new LimitTexts(
            Title: "Live capture kernel buffer size",
            Description: "Size of the operating-system kernel capture ring buffer allocated per open live interface.",
            Reason: "A tiny kernel buffer drops bursts when user space pauses, whereas an unbounded kernel buffer pins non-paged system memory.",
            Benefit: "Absorbs half a second of gigabit traffic bursts in kernel memory without risking host memory exhaustion.",
            SmallerValues: "Uses less kernel memory per interface: 4 MiB fits low-rate CAN or DNS monitoring but drops bursts sooner.",
            LargerValues: "Absorbs longer traffic spikes on 10 GbE links: 512 MiB pins half a gibibyte of kernel ring memory.",
            OffEffect: "Passes 2147483647 bytes on one interface and tapers floor(2 * 2147483647 / (N + 1)) across N > 1 interfaces in any mode."));

    /// <summary>Maximum UTF-8 byte length of a BPF capture filter expression (<c>live.maxFilterLength</c>, default 8
    /// KiB, range 64 B to 1 MiB).</summary>
    /// <remarks>
    /// Limit record: 8,192 bytes (8 KiB), range 64 B to 1 MiB, <c>off</c> allowed · threat: arbitrarily huge BPF text
    /// causing excessive unmanaged allocations and long optimizer passes in <c>pcap_compile</c> · INPUT,
    /// configurable via
    /// all settings front ends and <see cref="LiveSourceOptions.MaxFilterLength"/>.
    /// </remarks>
    public static LimitDefinition MaxFilterLength { get; } = new(
        "live.maxFilterLength",
        LimitUnits.Bytes,
        defaultValue: 8L << 10,
        minimum: 64,
        maximum: 1L << 20,
        new LimitTexts(
            Title: "Largest live capture filter",
            Description: "The largest UTF-8 length of a BPF capture filter passed to the native compiler; a longer expression is refused before compilation.",
            Reason: "An arbitrarily huge filter expression forces large unmanaged allocations and long BPF optimizer passes in libpcap.",
            Benefit: "Multi-clause host and port filters compile normally while megabyte filter inputs fail immediately with a clear message.",
            SmallerValues: "Refuses long generated host lists sooner: 256 bytes rejects a filter naming twenty IP addresses.",
            LargerValues: "Permits large generated allow-lists: 64 KiB compiles thousands of port or subnet clauses.",
            OffEffect: "Removes the length check before native BPF compilation up to the managed string limit."));

    /// <summary>Maximum number of interfaces enumerated from the OS capture driver (<c>live.maxInterfaces</c>, default
    /// 4,096, range 1 to 65,536).</summary>
    /// <remarks>
    /// Limit record: 4,096 interfaces, range 1 to 65,536, <c>off</c> allowed · threat: misconfigured container hosts or
    /// virtual-device leaks exposing tens of thousands of adapters during discovery · INPUT, fails closed with
    /// <see cref="LiveCaptureErrorCode.LimitExceeded"/> rather than silently truncating.
    /// </remarks>
    public static LimitDefinition MaxInterfaces { get; } = new(
        "live.maxInterfaces",
        LimitUnits.Count,
        defaultValue: 4_096,
        minimum: 1,
        maximum: 65_536,
        new LimitTexts(
            Title: "Maximum enumerated live interfaces",
            Description: "The largest number of capture interfaces read from the host driver; a larger list is refused with a limit error.",
            Reason: "Misconfigured container hosts or virtual-interface leaks can expose tens of thousands of pseudo-devices during discovery.",
            Benefit: "Workstations and servers enumerate all adapters quickly while pathological virtual-device floods fail fast without silent truncation.",
            SmallerValues: "Stops discovery earlier on dense hosts: 64 refuses a container host with 100 veth pairs.",
            LargerValues: "Supports large virtualized routers: 16384 lists sixteen thousand virtual interfaces.",
            OffEffect: "Enumerates every interface returned by pcap_findalldevs without a count ceiling."));

    /// <summary>Every limit declared by <c>NetworkInspector.Sources.Live</c>, in key order.</summary>
    public static IReadOnlyList<LimitDefinition> All { get; } = Array.AsReadOnly<LimitDefinition>([
        KernelBufferSize,
        MaxFilterLength,
        MaxInterfaces,
        SnapLength,
    ]);

    #endregion
}

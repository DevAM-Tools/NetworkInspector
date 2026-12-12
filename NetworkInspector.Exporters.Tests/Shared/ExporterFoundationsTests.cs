// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests.Shared;

/// <summary>
/// Spec and code tests for exporter assembly boundaries, the six-limit <see cref="ExporterLimits"/> catalog,
/// precedence/off semantics, and <see cref="PooledBuffer"/> safety guards.
/// </summary>
internal sealed partial class ExporterFoundationsTests
{
    [GeneratedRegex(@"\d")]
    private static partial Regex DigitRegex();

    [Test]
    [Property("Card", "TEST-EXPORTERS-STANDALONE")]
    public async Task AssemblyReferenceBoundariesMatchStandaloneAndDuckDbSplit()
    {
        System.Reflection.AssemblyName[] coreExporterRefs = typeof(PcapngExporter).Assembly.GetReferencedAssemblies();
        HashSet<string> coreRefNames = new(coreExporterRefs.Select(static a => a.Name ?? string.Empty),
            StringComparer.Ordinal);

        await Assert.That(coreRefNames).Contains("NetworkInspector.Core");
        await Assert.That(coreRefNames).Contains("Parquet");

        string[] forbiddenCoreRefs =
        [
            "DuckDB.NET.Data",
            "NetworkInspector.Exporters.DuckDb",
            "NetworkInspector.Protocols",
            "NetworkInspector.Sources",
            "NetworkInspector.Sources.Live",
            "NetworkInspector.Filter",
            "NetworkInspector.Sessions",
            "NetworkInspector.BaseApp",
            "NetworkInspector.Cli",
        ];

        foreach (string forbidden in forbiddenCoreRefs)
        {
            await Assert.That(coreRefNames.Contains(forbidden)).IsFalse();
        }

        System.Reflection.AssemblyName[] duckDbRefs = typeof(DuckDbExporter).Assembly.GetReferencedAssemblies();
        HashSet<string> duckRefNames = new(duckDbRefs.Select(static a => a.Name ?? string.Empty),
            StringComparer.Ordinal);

        await Assert.That(duckRefNames).Contains("NetworkInspector.Exporters");
        await Assert.That(duckRefNames).Contains("DuckDB.NET.Data");
    }

    [Test]
    [Property("Card", "TEST-EXPORTERS-LIMIT-CATALOG")]
    public async Task ExporterLimitsCatalogIsValidIdempotentAndEnforcesExplicitOverLiveAndOff()
    {
        await Assert.That(ExporterLimits.All.Count).IsEqualTo(6);
        await Assert.That(LimitCatalog.Check(ExporterLimits.All)).IsEmpty();

        // Check bounds and concrete numeric examples in key descriptions
        await Assert.That(ExporterLimits.BatchPackets.Default).IsEqualTo(50_000L);
        await Assert.That(ExporterLimits.BatchPackets.Minimum).IsEqualTo(1L);
        await Assert.That(ExporterLimits.BatchPackets.Maximum).IsEqualTo(int.MaxValue);
        await Assert.That(ExporterLimits.BatchPackets.AllowOff).IsTrue();

        await Assert.That(ExporterLimits.BatchBytes.Default).IsEqualTo(16L << 20);
        await Assert.That(ExporterLimits.BatchBytes.Minimum).IsEqualTo(1L);
        await Assert.That(ExporterLimits.BatchBytes.Maximum).IsEqualTo(1L << 30);
        await Assert.That(ExporterLimits.BatchBytes.AllowOff).IsTrue();

        await Assert.That(ExporterLimits.NestingDepth.Default).IsEqualTo(16L);
        await Assert.That(ExporterLimits.NestingDepth.Minimum).IsEqualTo(1L);
        await Assert.That(ExporterLimits.NestingDepth.Maximum).IsEqualTo(1_024L);
        await Assert.That(ExporterLimits.NestingDepth.AllowOff).IsTrue();

        await Assert.That(ExporterLimits.MaxTextLength.Default).IsEqualTo(256L);
        await Assert.That(ExporterLimits.MaxTextLength.Minimum).IsEqualTo(1L);
        await Assert.That(ExporterLimits.MaxTextLength.Maximum).IsEqualTo(16_777_216L);
        await Assert.That(ExporterLimits.MaxTextLength.AllowOff).IsTrue();

        await Assert.That(ExporterLimits.BlfMaxContainerSize.Default).IsEqualTo(10L << 20);
        await Assert.That(ExporterLimits.BlfMaxContainerSize.Minimum).IsEqualTo(64L << 10);
        await Assert.That(ExporterLimits.BlfMaxContainerSize.Maximum).IsEqualTo(64L << 20);
        await Assert.That(ExporterLimits.BlfMaxContainerSize.AllowOff).IsFalse();

        await Assert.That(ExporterLimits.PcapngSnapLength.Default).IsEqualTo(128L << 20);
        await Assert.That(ExporterLimits.PcapngSnapLength.Minimum).IsEqualTo(1L);
        await Assert.That(ExporterLimits.PcapngSnapLength.Maximum).IsEqualTo(2_147_483_612L);
        await Assert.That(ExporterLimits.PcapngSnapLength.AllowOff).IsTrue();

        foreach (LimitDefinition def in ExporterLimits.All)
        {
            await Assert.That(DigitRegex().IsMatch(def.Texts.Description)).IsTrue();
            await Assert.That(DigitRegex().IsMatch(def.Texts.SmallerValues)).IsTrue();
            await Assert.That(DigitRegex().IsMatch(def.Texts.LargerValues)).IsTrue();
        }

        // Idempotent registration on SettingsManager
        using SettingsManager manager = new();
        ExporterLimits.Register(manager);
        ExporterLimits.Register(manager);
        foreach (LimitDefinition def in ExporterLimits.All)
        {
            await Assert.That(manager.TryGetSetting(def.Key, out _)).IsTrue();
        }

        // Uniform explicit > live > default precedence + genuine LimitValue.Off
        LimitWriter packetsWriter = new(ExporterLimits.BatchPackets);
        await Assert.That(packetsWriter.TrySet(LimitValue.Of(1_234), out _)).IsTrue();

        await Assert.That(ExporterLimits.Resolve(null, null, ExporterLimits.BatchPackets))
            .IsEqualTo(LimitValue.Of(50_000));
        await Assert.That(ExporterLimits.Resolve(null, packetsWriter.Limit, ExporterLimits.BatchPackets))
            .IsEqualTo(LimitValue.Of(1_234));
        await Assert.That(ExporterLimits.Resolve(LimitValue.Of(42), packetsWriter.Limit, ExporterLimits.BatchPackets))
            .IsEqualTo(LimitValue.Of(42));
        await Assert.That(ExporterLimits.Resolve(LimitValue.Off, packetsWriter.Limit, ExporterLimits.BatchPackets)
            .IsOff).IsTrue();

        await Assert.That(packetsWriter.TrySet(LimitValue.Off, out _)).IsTrue();
        await Assert.That(ExporterLimits.Resolve(null, packetsWriter.Limit, ExporterLimits.BatchPackets).IsOff)
            .IsTrue();

        // ValidateValue rejects out-of-range and Off on BlfMaxContainerSize
        await Assert.That(() => ExporterLimits.ValidateValue(
            LimitValue.Off, ExporterLimits.BlfMaxContainerSize, "size"))
            .Throws<ArgumentOutOfRangeException>()
            .WithMessageContaining("export.blfMaxContainerSize");
        await Assert.That(() => ExporterLimits.ValidateValue(
            LimitValue.Of(0), ExporterLimits.MaxTextLength, "maxLength"))
            .Throws<ArgumentOutOfRangeException>()
            .WithMessageContaining("export.maxTextLength");
    }

    [Test]
    public async Task PooledBufferReserveRejectsNegativeCount()
    {
        PooledBuffer buffer = new(16);
        try
        {
            await Assert.That(() => buffer.Reserve(-1)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(buffer.Length).IsEqualTo(0);
        }
        finally
        {
            buffer.Return();
        }
    }
}

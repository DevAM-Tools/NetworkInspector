// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// The metadata reader on compiled files: what it reads (entries, versions, host requirement, licenses), what it
/// refuses
/// (foreign images, look-alike attributes), and how a damaged or oversized part becomes a problem instead of an
/// exception.
/// </summary>
[ClassDataSource<KindContracts>(Shared = SharedType.PerTestSession)]
[Category("Slow")] // Slow by design: every test compiles or copies plugin assemblies (Roslyn, 0.1–0.5 s each).
internal sealed class PluginMetadataReaderTests(KindContracts contracts)
{
    #region Helpers

    /// <summary>The fixture (kept so the session builds the contracts before the first test).</summary>
    private readonly KindContracts _Contracts = contracts;

    /// <summary>A generous ceiling for the reads that are not about the limit.</summary>
    private const long _Ceiling = 4L * 1024 * 1024;

    /// <summary>The plugin class body used by most sources.</summary>
    private const string _Body = " : Sample.Application.Contract.ISamplePlugin { public void Configure(Sample.Application.Contract.SamplePluginBuilder builder) { } }";

    /// <summary>A healthy entry type with the given attributes; <paramref name="prefix"/> goes between the using and
    /// the namespace.</summary>
    private static string _Plugin(string attributes, string prefix = "") =>
        "using NetworkInspector.Plugins.Abstractions;\n" + prefix + "\nnamespace P { " + attributes + " public sealed class One" + _Body + " }";

    /// <summary>Compiles a plugin source against the kind contracts into the folder.</summary>
    private static string _Compile(TempFolder folder, string source, string? informationalVersion = "1.0.0",
        IReadOnlyList<(string Name, byte[] Content)>? resources = null, OutputKind kind = OutputKind
            .DynamicallyLinkedLibrary) =>
        TestAssemblyCompiler.Compile(folder.FilePath("p-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)
            + ".dll"),
            "P" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture), source, KindContracts.ReferencePaths, kind,
                resources, informationalVersion);

    /// <summary>A valid inventory with one plugin entry.</summary>
    private static byte[] _Inventory()
    {
        using MemoryStream stream = new();
        new LicenseInventory([new LicenseEntry(LicenseEntryKind.Plugin, "One", "1.0.0", "MIT", "Copyright (c) One", "Text.", null, null)]).Write(stream);
        return stream.ToArray();
    }

    /// <summary>Overwrites four little-endian bytes of a file.</summary>
    private static void _Patch(string path, long offset, uint value)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.ReadWrite);
        stream.Position = offset;
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        stream.Write(bytes);
    }

    /// <summary>The file offsets of the first manifest resource's Offset column and of its length prefix.</summary>
    private static (long OffsetColumn, long LengthPrefix) _ResourceOffsets(string path)
    {
        using FileStream stream = File.OpenRead(path);
        using PEReader pe = new(stream);
        MetadataReader reader = pe.GetMetadataReader();
        ManifestResource resource = reader.GetManifestResource(reader.ManifestResources.First());
        DirectoryEntry directory = pe.PEHeaders.CorHeader!.ResourcesDirectory;
        _ = pe.PEHeaders.TryGetDirectoryOffset(directory, out int start);
        return (pe.PEHeaders.MetadataStartOffset + System.Reflection.Metadata.Ecma335.MetadataReaderExtensions
            .GetTableMetadataOffset(reader,
            System.Reflection.Metadata.Ecma335.TableIndex.ManifestResource), start + resource.Offset);
    }

    #endregion

    #region Foreign files

    [Test]
    public async Task ANativeFileIsNotAnAssembly()
    {
        using TempFolder folder = new("reader-native");
        string path = folder.FilePath("native.dll");
        NativePeWriter.Write(path);

        ScannedFile file = PluginMetadataReader.Inspect(path, _Ceiling);

        await Assert.That(file.IsAssembly).IsFalse();
        await Assert.That(file.Entries).IsEmpty();
        await Assert.That(file.Cacheable).IsTrue();
    }

    [Test]
    public async Task ANetModuleIsNotAnAssembly()
    {
        using TempFolder folder = new("reader-module");
        string path = _Compile(folder, "namespace P { public sealed class A { } }", informationalVersion: null, kind: OutputKind.NetModule);

        ScannedFile file = PluginMetadataReader.Inspect(path, _Ceiling);

        await Assert.That(file.IsAssembly).IsFalse();
        await Assert.That(file.Entries).IsEmpty();
    }

    [Test]
    public async Task AnAssemblyWithoutTheAbstractionsReferenceHasNoEntries()
    {
        using TempFolder folder = new("reader-no-abstractions");
        string path = TestAssemblyCompiler.Compile(folder.FilePath("plain.dll"), "Plain", "namespace P { public sealed class A { } }");

        ScannedFile file = PluginMetadataReader.Inspect(path, _Ceiling);

        await Assert.That(file.Entries).IsEmpty();
    }

    [Test]
    public async Task AFakeEntryAttributeDefinedInThePluginDoesNotCount()
    {
        using TempFolder folder = new("reader-fake-attribute");
        string path = _Compile(folder,
            "namespace NetworkInspector.Plugins.Abstractions { public sealed class PluginEntryAttribute(string a, string b, string c) : System.Attribute { } }\n"
            + "namespace P { [NetworkInspector.Plugins.Abstractions.PluginEntry(\"P.One\", \"One\", \"\")] public sealed class One" + _Body + " }");

        ScannedEntry entry = PluginMetadataReader.Inspect(path, _Ceiling).Entries.Single();

        await Assert.That(entry.HasEntry).IsFalse();
        await Assert.That(entry.Name).IsNull();
    }

    #endregion

    #region Versions

    [Test]
    public async Task TheInformationalVersionIsReadWithoutItsBuildMetadata()
    {
        using TempFolder folder = new("reader-version");
        string cut = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One\", \"\")]"), informationalVersion: "1.2.3-beta.1+abc");
        string plain = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One\", \"\")]"), informationalVersion: "1.2.3");

        await Assert.That(PluginMetadataReader.Inspect(cut, _Ceiling).Version).IsEqualTo("1.2.3-beta.1");
        await Assert.That(PluginMetadataReader.Inspect(plain, _Ceiling).Version).IsEqualTo("1.2.3");
    }

    [Test]
    public async Task AMissingInformationalVersionFallsBackToTheAssemblyVersion()
    {
        using TempFolder folder = new("reader-assembly-version");
        string path = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One\", \"\")]", "[assembly: System.Reflection.AssemblyVersion(\"4.5.6.7\")]"),
            informationalVersion: null);

        ScannedFile file = PluginMetadataReader.Inspect(path, _Ceiling);

        await Assert.That(file.Version).IsEqualTo("4.5.6");
        await Assert.That(file.VersionSize).IsEqualTo(-1L);
    }

    [Test]
    public async Task ALongInformationalVersionIsReturnedAsWritten()
    {
        using TempFolder folder = new("reader-long-version");
        string version = "1.0.0-" + new string('v', 294);
        string path = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One\", \"\")]"), informationalVersion: version);

        await Assert.That(PluginMetadataReader.Inspect(path, _Ceiling).Version).IsEqualTo(version);
    }

    #endregion

    #region Entries

    [Test]
    public async Task AVanishedFileIsUnreadableAndNotCached()
    {
        using TempFolder folder = new("reader-vanished");

        ScannedFile file = PluginMetadataReader.Inspect(folder.FilePath("gone.dll"), _Ceiling);

        await Assert.That(file.IsAssembly).IsFalse();
        await Assert.That(file.Entries).IsEmpty();
        await Assert.That(file.Length).IsEqualTo(0L);
        await Assert.That(file.Cacheable).IsFalse();
    }

    [Test]
    public async Task ANestedPublicEntryTypeIsReadWithItsNestedName()
    {
        using TempFolder folder = new("reader-nested");
        string path = _Compile(folder, "using NetworkInspector.Plugins.Abstractions;\nnamespace P { public static class Outer { "
            + "[PluginEntry(\"P.Inner\", \"Inner\", \"\")] public sealed class Inner" + _Body + " } }");

        ScannedEntry entry = PluginMetadataReader.Inspect(path, _Ceiling).Entries.Single();

        await Assert.That(entry.TypeName).IsEqualTo("P.Outer+Inner");
        await Assert.That(entry.DeclarationProblem).IsNull();
        await Assert.That(entry.Name).IsEqualTo("P.Inner");
    }

    /// <summary>
    /// A damaged NestedClass table that makes an entry type its own enclosing type is refused as no assembly. Catches a
    /// recursive
    /// nesting walk, which would overflow the stack and end the process before anybody accepted the file.
    /// </summary>
    [Test]
    public async Task ACyclicNestingIsNotAnAssembly()
    {
        using TempFolder folder = new("reader-nesting-cycle");
        string path = _Compile(folder, "using NetworkInspector.Plugins.Abstractions;\nnamespace P { public static class Outer { "
            + "[PluginEntry(\"P.Inner\", \"Inner\", \"\")] public sealed class Inner" + _Body + " } }");
        _PatchEnclosingToItself(path, "Inner");

        ScannedFile file = PluginMetadataReader.Inspect(path, _Ceiling);

        await Assert.That(file.IsAssembly).IsFalse();
        await Assert.That(file.Entries).IsEmpty();
    }

    /// <summary>Rewrites the NestedClass row of the type <paramref name="typeName"/> so that the type encloses
    /// itself.</summary>
    /// <param name="path">The compiled file.</param>
    /// <param name="typeName">The simple name of a nested type of the file.</param>
    private static void _PatchEnclosingToItself(string path, string typeName)
    {
        // Find the type's row and the file offset of its NestedClass row; the row is (NestedClass, EnclosingClass),
        // each a TypeDef
        // index of 2 bytes while the file has fewer than 65,536 type definitions (true for every test source).
        long offset = -1;
        int row = 0;
        using (FileStream stream = File.OpenRead(path))
        using (PEReader pe = new(stream))
        {
            MetadataReader reader = pe.GetMetadataReader();
            TypeDefinitionHandle handle = reader.TypeDefinitions.Single(h => reader.GetString(reader.GetTypeDefinition(
                h).Name) == typeName);
            row = System.Reflection.Metadata.Ecma335.MetadataTokens.GetRowNumber(handle);
            int tableOffset = System.Reflection.Metadata.Ecma335.MetadataReaderExtensions.GetTableMetadataOffset(reader,
                System.Reflection.Metadata.Ecma335.TableIndex.NestedClass);
            int rowSize = System.Reflection.Metadata.Ecma335.MetadataReaderExtensions.GetTableRowSize(reader,
                System.Reflection.Metadata.Ecma335.TableIndex.NestedClass);
            int rows = System.Reflection.Metadata.Ecma335.MetadataReaderExtensions.GetTableRowCount(reader,
                System.Reflection.Metadata.Ecma335.TableIndex.NestedClass);
            byte[] image = File.ReadAllBytes(path);
            for (int index = 0; index < rows && offset < 0; index++)
            {
                long rowStart = pe.PEHeaders.MetadataStartOffset + tableOffset + ((long)index * rowSize);
                if (BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(checked((int)rowStart), 2)) == row)
                {
                    offset = rowStart + 2;
                }
            }
        }

        if (offset < 0)
        {
            throw new InvalidOperationException(typeName + " has no NestedClass row.");
        }

        using FileStream target = new(path, FileMode.Open, FileAccess.ReadWrite);
        target.Position = offset;
        Span<byte> bytes = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, checked((ushort)row));
        target.Write(bytes);
    }

    [Test]
    public async Task GenericAndInternalEntryTypesHaveDeclarationProblems()
    {
        using TempFolder folder = new("reader-declarations");
        string path = _Compile(folder, "using NetworkInspector.Plugins.Abstractions;\nnamespace P {\n"
            + "[PluginEntry(\"P.Gen\", \"Gen\", \"\")] public sealed class Gen<T>" + _Body + "\n"
            + "[PluginEntry(\"P.Hidden\", \"Hidden\", \"\")] internal sealed class Hidden" + _Body + "\n}");

        IReadOnlyList<ScannedEntry> entries = PluginMetadataReader.Inspect(path, _Ceiling).Entries;

        await Assert.That(entries.Select(static entry => entry.DeclarationProblem ?? string.Empty))
            .IsEquivalentTo(["Entry type 'P.Gen`1' must not be generic.", "Entry type 'P.Hidden' must be public."]);
    }

    [Test]
    public async Task TheEntryValuesAndTheKindBuilderAreRead()
    {
        using TempFolder folder = new("reader-entry");
        string path = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One plugin\", \"Does one thing.\")]"));

        ScannedEntry entry = PluginMetadataReader.Inspect(path, _Ceiling).Entries.Single();

        await Assert.That(entry.TypeName).IsEqualTo("P.One");
        await Assert.That(entry.HasEntry).IsTrue();
        await Assert.That(entry.Name).IsEqualTo("P.One");
        await Assert.That(entry.UiName).IsEqualTo("One plugin");
        await Assert.That(entry.Description).IsEqualTo("Does one thing.");
        await Assert.That(entry.KindBuilders).IsEquivalentTo([new InterfaceRef("Sample.Application.Contract", "SamplePluginBuilder", "Sample.Application.Contract")]);
        await Assert.That(entry.Interfaces).Contains(new InterfaceRef("Sample.Application.Contract", "ISamplePlugin", "Sample.Application.Contract"));
    }

    #endregion

    #region Host requirement

    [Test]
    public async Task TheHostRequirementIsReadWithBothBounds()
    {
        using TempFolder folder = new("reader-host-both");
        string path = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One\", \"\")] [PluginRequiresHost(\"2.0.0\", MaximumExclusive = \"3.0.0\")]"));

        ScannedEntry entry = PluginMetadataReader.Inspect(path, _Ceiling).Entries.Single();

        await Assert.That(entry.HostMinimum).IsEqualTo("2.0.0");
        await Assert.That(entry.HostMaximumExclusive).IsEqualTo("3.0.0");
        await Assert.That(entry.HostProblem).IsNull();
    }

    [Test]
    public async Task AMinimumOnlyLeavesTheMaximumNull()
    {
        using TempFolder folder = new("reader-host-minimum");
        string path = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One\", \"\")] [PluginRequiresHost(\"2.0.0\")]"));

        ScannedEntry entry = PluginMetadataReader.Inspect(path, _Ceiling).Entries.Single();

        await Assert.That(entry.HostMinimum).IsEqualTo("2.0.0");
        await Assert.That(entry.HostMaximumExclusive).IsNull();
    }

    [Test]
    public async Task NoHostAttributeMeansNoRequirementAndNoProblem()
    {
        using TempFolder folder = new("reader-host-none");
        string path = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One\", \"\")]"));

        ScannedEntry entry = PluginMetadataReader.Inspect(path, _Ceiling).Entries.Single();

        await Assert.That(entry.HostMinimum).IsNull();
        await Assert.That(entry.HostProblem).IsNull();
        await Assert.That(entry.HostBlobSize).IsEqualTo(-1L);
    }

    [Test]
    public async Task ALookAlikeHostAttributeDefinedInThePluginIsIgnored()
    {
        using TempFolder folder = new("reader-host-fake");
        string path = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One\", \"\")] [NetworkInspector.Plugins.Abstractions.PluginRequiresHost(\"9.0.0\")]",
            "namespace NetworkInspector.Plugins.Abstractions { public sealed class PluginRequiresHostAttribute(string m) : System.Attribute { } }"));

        ScannedEntry entry = PluginMetadataReader.Inspect(path, _Ceiling).Entries.Single();

        await Assert.That(entry.HostMinimum).IsNull();
        await Assert.That(entry.HostProblem).IsNull();
    }

    [Test]
    public async Task AHostBlobOverTheCeilingIsAMarkerAndNotCacheable()
    {
        using TempFolder folder = new("reader-host-size");
        string path = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One\", \"\")] [PluginRequiresHost(\"" + new string('9', 100) + "\")]"));

        ScannedFile file = PluginMetadataReader.Inspect(path, 64);
        ScannedEntry entry = file.Entries.Single();

        await Assert.That(entry.HostProblem).IsEqualTo(Invariant($"size:{entry.HostBlobSize}"));
        await Assert.That(entry.HostBlobSize).IsGreaterThan(64L);
        await Assert.That(entry.HostMinimum).IsNull();
        await Assert.That(file.Cacheable).IsFalse();
    }

    [Test]
    public async Task ANullMinimumIsAProblem()
    {
        using TempFolder folder = new("reader-host-null");
        string path = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One\", \"\")] [PluginRequiresHost(null!)]"));

        ScannedEntry entry = PluginMetadataReader.Inspect(path, _Ceiling).Entries.Single();

        await Assert.That(entry.HostProblem).IsEqualTo("the [PluginRequiresHost] minimum is missing");
        await Assert.That(entry.HostMinimum).IsNull();
    }

    #endregion

    #region Licenses

    [Test]
    public async Task NoResourceMeansNoLicensesAndSizeMinusOne()
    {
        using TempFolder folder = new("reader-no-licenses");
        string path = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One\", \"\")]"));

        ScannedFile file = PluginMetadataReader.Inspect(path, _Ceiling);

        await Assert.That(file.LicenseSize).IsEqualTo(-1L);
        await Assert.That(file.Licenses).IsNull();
        await Assert.That(file.LicenseProblem).IsNull();
    }

    [Test]
    public async Task AnEmbeddedInventoryIsRead()
    {
        using TempFolder folder = new("reader-licenses");
        byte[] inventory = _Inventory();
        string path = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One\", \"\")]"), resources: [(LicenseInventory.ResourceName, inventory)]);

        ScannedFile file = PluginMetadataReader.Inspect(path, _Ceiling);

        await Assert.That(file.LicenseSize).IsEqualTo((long)inventory.Length);
        await Assert.That(file.Licenses!.Entries.Single().Name).IsEqualTo("One");
    }

    [Test]
    public async Task DamagedJsonIsALicenseProblem()
    {
        using TempFolder folder = new("reader-damaged-licenses");
        string path = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One\", \"\")]"),
            resources: [(LicenseInventory.ResourceName, Encoding.UTF8.GetBytes("{ not json"))]);

        ScannedFile file = PluginMetadataReader.Inspect(path, _Ceiling);

        await Assert.That(file.LicenseProblem!).StartsWith("the license inventory cannot be read: ");
        await Assert.That(file.Licenses).IsNull();
    }

    [Test]
    public async Task AResourceOffsetOutsideTheDirectoryIsALicenseProblem()
    {
        using TempFolder folder = new("reader-resource-offset");
        string path = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One\", \"\")]"), resources: [(LicenseInventory.ResourceName, _Inventory())]);
        _Patch(path, _ResourceOffsets(path).OffsetColumn, 0x7FFF_FFF0);

        ScannedFile file = PluginMetadataReader.Inspect(path, _Ceiling);

        await Assert.That(file.LicenseProblem).IsEqualTo("the license inventory resource lies outside the resources directory");
    }

    [Test]
    public async Task AResourceLengthBeyondTheDirectoryIsALicenseProblem()
    {
        using TempFolder folder = new("reader-resource-length");
        string path = _Compile(folder, _Plugin("[PluginEntry(\"P.One\", \"One\", \"\")]"), resources: [(LicenseInventory.ResourceName, _Inventory())]);
        _Patch(path, _ResourceOffsets(path).LengthPrefix, 0xFFFF_FFF0);

        ScannedFile file = PluginMetadataReader.Inspect(path, _Ceiling);

        await Assert.That(file.LicenseProblem).IsEqualTo("the license inventory resource is longer than the resources directory");
    }

    #endregion
}

// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// Reads the facts of one plugin candidate with System.Reflection.Metadata: entry candidates with their identity and
/// host
/// requirement, the informational version, and the embedded license inventory. Never loads the assembly and never runs
/// its
/// code. Stateless; thread-safe (the scan runs it in parallel, one file per call).
/// </summary>
/// <remarks>
/// The names of the abstractions are never string literals: they are read once from the contract's own types, so the
/// generic plugin system names no application type and no hard-coded contract name.
/// Security: every value comes from an untrusted file in a folder the user pointed at. Attribute blobs and the license
/// resource are measured before they are decoded or read and refused above the <c>plugins.metadataSize</c> ceiling; a
/// constructor of a plugin's own look-alike attribute never counts. Rejected: loading the assembly to ask it (runs type
/// initializers and module constructors of a file nobody accepted yet) and Mono.Cecil (a new dependency for what the
/// in-box
/// reader does). Residual risk: a crafted image can still make the in-box reader throw; every such exception becomes an
/// unreadable or non-assembly result for that one file.
/// </remarks>
internal static class PluginMetadataReader
{
    #region Contract names

    /// <summary>The namespace of the abstractions.</summary>
    private static readonly string _AbstractionsNamespace = typeof(IPluginModule)
        .Namespace!; // Non-null: a namespaced type.

    /// <summary>The name of the abstractions assembly.</summary>
    private static readonly string _AbstractionsAssembly = typeof(IPluginModule).Assembly.GetName()
        .Name!; // Non-null: a loaded assembly has a name.

    /// <summary>The name of the non-generic module interface.</summary>
    private static readonly string _ModuleName = typeof(IPluginModule).Name;

    /// <summary>The metadata name of the generic module interface (<c>IPluginModule`1</c>).</summary>
    private static readonly string _GenericModuleName = typeof(IPluginModule<>).Name;

    /// <summary>The name of the entry attribute.</summary>
    private static readonly string _EntryAttributeName = nameof(PluginEntryAttribute);

    /// <summary>The name of the host requirement attribute.</summary>
    private static readonly string _HostAttributeName = nameof(PluginRequiresHostAttribute);

    /// <summary>The named argument of the host maximum.</summary>
    private const string _MaximumArgument = nameof(PluginRequiresHostAttribute.MaximumExclusive);

    /// <summary>The type name of string arguments as the decoder reports it.</summary>
    private const string _StringType = nameof(PrimitiveTypeCode.String);

    #endregion

    #region Inspect

    /// <summary>
    /// Reads the facts of one candidate; never loads the assembly and never runs its code. Every read problem yields a
    /// result
    /// instead of an exception, because candidates come from a folder the user pointed at.
    /// </summary>
    /// <param name="path">Full path of the candidate.</param>
    /// <param name="metadataCeiling">The ceiling of <c>plugins.metadataSize</c> read once for this scan
    /// (<see cref="long.MaxValue"/> when off).</param>
    /// <returns>The facts; <see cref="ScannedFile.Cacheable"/> is false when the file could not be read or a value was
    /// over the ceiling.</returns>
    internal static ScannedFile Inspect(string path, long metadataCeiling)
    {
        FileInfo info = new(path);
        long length = 0;
        long ticks = 0;
        try
        {
            // Stamps before the read: a stamp from before the read can only be older than the content, so a file
            // replaced
            // during the read differs from its stamp at the next scan and is read again.
            length = info.Length;
            ticks = info.LastWriteTimeUtc.Ticks;

            // FileShare.ReadWrite | Delete: never block an installer. LeaveOpen: the license window reads the same
            // stream after
            // the PEReader read headers and metadata (PrefetchMetadata keeps no image, so GetSectionData is not
            // available).
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                4096,
                FileOptions.RandomAccess);
            using PEReader pe = new(stream, PEStreamOptions.PrefetchMetadata | PEStreamOptions.LeaveOpen);
            if (!pe.HasMetadata)
            {
                return _NotAssembly(info.FullName, length, ticks);
            }

            MetadataReader reader = pe.GetMetadataReader();
            if (!reader.IsAssembly || !_ReferencesAbstractions(reader))
            {
                // Cheap reject: an entry type must list IPluginModule of the abstractions assembly.
                return _NotAssembly(info.FullName, length, ticks);
            }

            List<ScannedEntry> entries = _ReadEntries(reader, metadataCeiling, out bool overLimit);
            if (entries.Count == 0)
            {
                return _NotAssembly(info.FullName, length, ticks) with { IsAssembly = true };
            }

            string version = _ReadVersion(reader, metadataCeiling, out long versionSize, ref overLimit);
            (long licenseSize, string? licenseProblem, LicenseInventory? licenses) = _ReadLicenses(pe, reader, stream,
                metadataCeiling, ref overLimit);
            return new ScannedFile(info.FullName, length, ticks, true, version, versionSize, licenseSize,
                licenseProblem, licenses, entries,
                Cacheable: !overLimit);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A locked file: zeros never match a real file, so it is inspected again next time.
            return _Unreadable(info.FullName);
        }
        catch (Exception ex) when (ex is BadImageFormatException or InvalidOperationException or ArgumentException
            or OverflowException or NotSupportedException)
        {
            // A damaged or foreign image does not change by itself: remembered for the current length and time.
            return _NotAssembly(info.FullName, length, ticks);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            // Untrusted bytes: one bad file must not end the scan; unknown cause, so not remembered.
            return _Unreadable(info.FullName);
        }
    }

    /// <summary>A file that is no plugin assembly, remembered for its stamps.</summary>
    /// <param name="fullPath">The full path.</param>
    /// <param name="length">The length taken before the read.</param>
    /// <param name="ticks">The write time taken before the read.</param>
    /// <returns>The result.</returns>
    private static ScannedFile _NotAssembly(string fullPath, long length, long ticks) =>
        new(fullPath, length, ticks, false, null, -1, -1, null, null, [], Cacheable: true);

    /// <summary>A file that could not be read; never cached.</summary>
    /// <param name="fullPath">The full path.</param>
    /// <returns>The result.</returns>
    private static ScannedFile _Unreadable(string fullPath) => new(fullPath, 0, 0, false, null, -1, -1, null, null, [],
        Cacheable: false);

    /// <summary>Whether the assembly references the abstractions; compares names without allocating.</summary>
    /// <param name="reader">The metadata.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool _ReferencesAbstractions(MetadataReader reader)
    {
        foreach (AssemblyReferenceHandle handle in reader.AssemblyReferences)
        {
            if (reader.StringComparer.Equals(reader.GetAssemblyReference(handle).Name, _AbstractionsAssembly))
            {
                return true;
            }
        }

        return false;
    }

    #endregion

    #region Entries

    /// <summary>
    /// The entry candidates: classes (no interface, not abstract) that list <c>IPluginModule</c> of the abstractions or
    /// carry
    /// <c>[PluginEntry]</c>, in ordinal name order.
    /// </summary>
    /// <param name="reader">The metadata.</param>
    /// <param name="ceiling">The metadata ceiling.</param>
    /// <param name="overLimit">Set when an attribute blob was over the ceiling.</param>
    /// <returns>The candidates.</returns>
    private static List<ScannedEntry> _ReadEntries(MetadataReader reader, long ceiling, out bool overLimit)
    {
        overLimit = false;
        List<ScannedEntry> entries = [];
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            if ((type.Attributes & (TypeAttributes.Interface | TypeAttributes.Abstract)) != 0)
            {
                continue;
            }

            // The type's own interface table: plain references, own interfaces, and IPluginModule<TBuilder> instances.
            List<InterfaceRef> interfaces = [];
            List<InterfaceRef> builders = [];
            bool implementsModule = false;
            foreach (InterfaceImplementationHandle implementation in type.GetInterfaceImplementations())
            {
                EntityHandle target = reader.GetInterfaceImplementation(implementation).Interface;
                implementsModule |= _AddInterface(reader, target, interfaces, builders);
            }

            CustomAttributeHandle entryAttribute = _FindAttribute(reader, type, _EntryAttributeName);
            if (!implementsModule && entryAttribute.IsNil)
            {
                continue;
            }

            entries.Add(_ReadEntry(reader, type, entryAttribute, ceiling, interfaces, builders, ref overLimit));
        }

        // Ordinal order by full name: the load order must not depend on the order a compiler emitted the types in.
        entries.Sort(static (left, right) => string.CompareOrdinal(left.TypeName, right.TypeName));
        return entries;
    }

    /// <summary>Records one interface of the interface table.</summary>
    /// <param name="reader">The metadata.</param>
    /// <param name="target">The interface handle.</param>
    /// <param name="interfaces">Receives a plain interface.</param>
    /// <param name="builders">Receives the builder of an <c>IPluginModule&lt;TBuilder&gt;</c> instance.</param>
    /// <returns><see langword="true"/> when the interface is the abstractions' <c>IPluginModule</c>.</returns>
    private static bool _AddInterface(MetadataReader reader, EntityHandle target, List<InterfaceRef> interfaces,
        List<InterfaceRef> builders)
    {
        switch (target.Kind)
        {
            case HandleKind.TypeReference:
                InterfaceRef reference = _Reference(reader, (TypeReferenceHandle)target);
                interfaces.Add(reference);
                return reference.Name == _ModuleName && reference.Namespace == _AbstractionsNamespace && reference.Scope
                    == _AbstractionsAssembly;
            case HandleKind.TypeDefinition:
                TypeDefinition own = reader.GetTypeDefinition((TypeDefinitionHandle)target);
                interfaces.Add(new InterfaceRef(reader.GetString(own.Namespace), reader.GetString(own.Name), string
                    .Empty));
                return false;
            case HandleKind.TypeSpecification:
                if (_TryReadModuleBuilder(reader, (TypeSpecificationHandle)target, out InterfaceRef builder))
                {
                    builders.Add(builder);
                }

                return false;
            default:
                return false;
        }
    }

    /// <summary>A type reference with its assembly scope; empty scope for any other resolution scope.</summary>
    /// <param name="reader">The metadata.</param>
    /// <param name="handle">The reference.</param>
    /// <returns>The reference.</returns>
    private static InterfaceRef _Reference(MetadataReader reader, TypeReferenceHandle handle)
    {
        TypeReference type = reader.GetTypeReference(handle);
        string scope = type.ResolutionScope.Kind == HandleKind.AssemblyReference
            ? reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope).Name)
            : string.Empty;
        return new InterfaceRef(reader.GetString(type.Namespace), reader.GetString(type.Name), scope);
    }

    /// <summary>
    /// Decodes a generic instance <c>IPluginModule&lt;TBuilder&gt;</c> of the abstractions and returns its builder; any
    /// other
    /// shape is ignored.
    /// </summary>
    /// <param name="reader">The metadata.</param>
    /// <param name="handle">The type specification.</param>
    /// <param name="builder">The builder when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for a module instance with one type argument.</returns>
    private static bool _TryReadModuleBuilder(MetadataReader reader, TypeSpecificationHandle handle,
        out InterfaceRef builder)
    {
        builder = default;
        BlobReader blob = reader.GetBlobReader(reader.GetTypeSpecification(handle).Signature);
        if (blob.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance)
        {
            return false;
        }

        // The generic type: a reference named IPluginModule`1 in the abstractions namespace and assembly.
        if (blob.ReadSignatureTypeCode() != SignatureTypeCode.TypeHandle)
        {
            return false;
        }

        EntityHandle generic = blob.ReadTypeHandle();
        if (generic.Kind != HandleKind.TypeReference)
        {
            return false;
        }

        InterfaceRef module = _Reference(reader, (TypeReferenceHandle)generic);
        if (module.Name != _GenericModuleName || module.Namespace != _AbstractionsNamespace || module.Scope
            != _AbstractionsAssembly
            || blob.ReadCompressedInteger() != 1 || blob.ReadSignatureTypeCode() != SignatureTypeCode.TypeHandle)
        {
            return false;
        }

        // The one type argument: the kind's builder.
        EntityHandle argument = blob.ReadTypeHandle();
        if (argument.Kind == HandleKind.TypeReference)
        {
            builder = _Reference(reader, (TypeReferenceHandle)argument);
            return true;
        }

        if (argument.Kind == HandleKind.TypeDefinition)
        {
            TypeDefinition own = reader.GetTypeDefinition((TypeDefinitionHandle)argument);
            builder = new InterfaceRef(reader.GetString(own.Namespace), reader.GetString(own.Name), string.Empty);
            return true;
        }

        return false;
    }

    /// <summary>Reads one entry candidate: declaration rules, the entry attribute, and the host requirement.</summary>
    /// <param name="reader">The metadata.</param>
    /// <param name="type">The type.</param>
    /// <param name="entryAttribute">The entry attribute, or a nil handle.</param>
    /// <param name="ceiling">The metadata ceiling.</param>
    /// <param name="interfaces">The plain interfaces.</param>
    /// <param name="builders">The kind builders.</param>
    /// <param name="overLimit">Set when a blob is over the ceiling.</param>
    /// <returns>The candidate.</returns>
    private static ScannedEntry _ReadEntry(MetadataReader reader, TypeDefinition type,
        CustomAttributeHandle entryAttribute, long ceiling,
        List<InterfaceRef> interfaces, List<InterfaceRef> builders, ref bool overLimit)
    {
        // Declaration rules decided from metadata alone, so the assembly stays unloaded.
        string name = _FullName(reader, type);
        string? declarationProblem = null;
        if (!_IsPublic(reader, type))
        {
            declarationProblem = Invariant($"Entry type '{name}' must be public.");
        }
        else if (type.GetGenericParameters().Count > 0)
        {
            declarationProblem = Invariant($"Entry type '{name}' must not be generic.");
        }

        // [PluginEntry]: measured before it is decoded; three string arguments.
        string? entryProblem = null;
        string?[] entryValues = [null, null, null];
        long entryBlobSize = -1;
        if (!entryAttribute.IsNil)
        {
            CustomAttribute attribute = reader.GetCustomAttribute(entryAttribute);
            entryBlobSize = reader.GetBlobReader(attribute.Value).Length;
            if (entryBlobSize > ceiling)
            {
                entryProblem = Invariant($"size:{entryBlobSize}");
                overLimit = true;
            }
            else if (!_TryReadStrings(attribute, 3, entryValues))
            {
                entryProblem = "the [PluginEntry] arguments cannot be read";
            }
        }

        (string? hostMinimum, string? hostMaximum, string? hostProblem, long hostBlobSize) = _ReadHost(reader, type,
            ceiling, ref overLimit);
        return new ScannedEntry(name, declarationProblem, !entryAttribute.IsNil, entryProblem, entryValues[0],
            entryValues[1], entryValues[2],
            hostMinimum, hostMaximum, hostProblem, entryBlobSize, hostBlobSize, interfaces, builders);
    }

    /// <summary>Reads <c>[PluginRequiresHost]</c>: one string minimum and the named string
    /// <c>MaximumExclusive</c>.</summary>
    /// <param name="reader">The metadata.</param>
    /// <param name="type">The type.</param>
    /// <param name="ceiling">The metadata ceiling.</param>
    /// <param name="overLimit">Set when the blob is over the ceiling.</param>
    /// <returns>The minimum (null without the attribute), the maximum, the problem, and the blob size (-1 without the
    /// attribute).</returns>
    private static (string? Minimum, string? Maximum, string? Problem, long BlobSize) _ReadHost(MetadataReader reader,
        TypeDefinition type,
        long ceiling, ref bool overLimit)
    {
        CustomAttributeHandle handle = _FindAttribute(reader, type, _HostAttributeName);
        if (handle.IsNil)
        {
            return (null, null, null, -1);
        }

        CustomAttribute attribute = reader.GetCustomAttribute(handle);
        long size = reader.GetBlobReader(attribute.Value).Length;
        if (size > ceiling)
        {
            overLimit = true;
            return (null, null, Invariant($"size:{size}"), size);
        }

        try
        {
            CustomAttributeValue<string> value = attribute.DecodeValue(AttributeArgumentTypes.Instance);
            if (value.FixedArguments.Length != 1 || value.FixedArguments[0].Type != _StringType)
            {
                return (null, null, "the [PluginRequiresHost] arguments cannot be read", size);
            }

            string? minimum = value.FixedArguments[0].Value as string;
            string? maximum = null;
            foreach (CustomAttributeNamedArgument<string> named in value.NamedArguments)
            {
                if (named.Kind != CustomAttributeNamedArgumentKind.Property || named.Name != _MaximumArgument || named
                    .Type != _StringType)
                {
                    return (null, null, "the [PluginRequiresHost] arguments cannot be read", size);
                }

                maximum = named.Value as string;
            }

            // A null minimum is a broken value, never "no requirement": HostMinimum is null only without the attribute.
            return minimum is null
                ? (null, null, "the [PluginRequiresHost] minimum is missing", size)
                : (minimum, maximum, null, size);
        }
        catch (BadImageFormatException)
        {
            return (null, null, "the [PluginRequiresHost] arguments cannot be read", size);
        }
    }

    /// <summary>Decodes an attribute with exactly <paramref name="count"/> string arguments into
    /// <paramref name="values"/>.</summary>
    /// <param name="attribute">The attribute.</param>
    /// <param name="count">The expected argument count.</param>
    /// <param name="values">Receives the values (a null argument stays null).</param>
    /// <returns><see langword="false"/> for another shape or a damaged blob.</returns>
    private static bool _TryReadStrings(CustomAttribute attribute, int count, string?[] values)
    {
        try
        {
            CustomAttributeValue<string> value = attribute.DecodeValue(AttributeArgumentTypes.Instance);
            if (value.FixedArguments.Length != count)
            {
                return false;
            }

            for (int index = 0; index < count; index++)
            {
                if (value.FixedArguments[index].Type != _StringType)
                {
                    return false;
                }

                values[index] = value.FixedArguments[index].Value as string;
            }

            return true;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// The custom attribute of the abstractions with the given name: its constructor is a member reference of a type
    /// reference in
    /// the abstractions namespace and assembly. A plugin's own look-alike (a method definition constructor) never
    /// counts.
    /// </summary>
    /// <param name="reader">The metadata.</param>
    /// <param name="type">The type.</param>
    /// <param name="attributeName">The attribute type name.</param>
    /// <returns>The attribute, or a nil handle.</returns>
    private static CustomAttributeHandle _FindAttribute(MetadataReader reader, TypeDefinition type,
        string attributeName)
    {
        foreach (CustomAttributeHandle handle in type.GetCustomAttributes())
        {
            CustomAttribute attribute = reader.GetCustomAttribute(handle);
            if (attribute.Constructor.Kind != HandleKind.MemberReference)
            {
                continue;
            }

            MemberReference constructor = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
            if (constructor.Parent.Kind != HandleKind.TypeReference)
            {
                continue;
            }

            InterfaceRef attributeType = _Reference(reader, (TypeReferenceHandle)constructor.Parent);
            if (attributeType.Name == attributeName && attributeType.Namespace == _AbstractionsNamespace
                && attributeType.Scope == _AbstractionsAssembly)
            {
                return handle;
            }
        }

        return default;
    }

    /// <summary>Full name with the namespace of the outermost type and <c>+</c> between nested types, like
    /// <see cref="Type.FullName"/>.</summary>
    /// <param name="reader">The metadata.</param>
    /// <param name="type">The type definition.</param>
    /// <returns>The name.</returns>
    /// <exception cref="BadImageFormatException">The nesting does not end: a cycle in the NestedClass table of a
    /// damaged file.</exception>
    /// <remarks>
    /// Security: the nesting comes from an untrusted file, and the metadata reader checks table shapes, not cycles. A
    /// recursive walk
    /// would overflow the stack on a cycle, which ends the process before anybody accepted the file. A chain holds
    /// every type
    /// definition at most once (format fact), so a longer one is refused through <see cref="_NextDeclaring"/>.
    /// Rejected: a fixed
    /// depth constant (an arbitrary bound below what the format allows).
    /// </remarks>
    private static string _FullName(MetadataReader reader, TypeDefinition type)
    {
        // Walk outward from the type to its outermost declaring type, collecting the names innermost first.
        List<string> names = [reader.GetString(type.Name)];
        TypeDefinition current = type;
        int steps = 0;
        while (_NextDeclaring(reader, current, ref steps) is { } declaring)
        {
            current = declaring;
            names.Add(reader.GetString(current.Name));
        }

        // The namespace belongs to the outermost type; nested names follow it, joined by '+'.
        names.Reverse();
        string joined = string.Join('+', names);
        string ns = reader.GetString(current.Namespace);
        return ns.Length == 0
            ? joined
            : ns + "." + joined;
    }

    /// <summary>Public means visible outside the assembly: a public top-level type, or a nested public type of public
    /// declaring types.</summary>
    /// <param name="reader">The metadata.</param>
    /// <param name="type">The type definition.</param>
    /// <returns><see langword="true"/> when public.</returns>
    /// <exception cref="BadImageFormatException">The nesting does not end: a cycle in the NestedClass table of a
    /// damaged file.</exception>
    /// <remarks>Security: walks the untrusted nesting iteratively with the bound of <see cref="_NextDeclaring"/>; see
    /// <see cref="_FullName"/>.</remarks>
    private static bool _IsPublic(MetadataReader reader, TypeDefinition type)
    {
        // A nested type is public only while every declaring type up to a public top-level type is public too.
        TypeDefinition current = type;
        int steps = 0;
        while (true)
        {
            TypeAttributes visibility = current.Attributes & TypeAttributes.VisibilityMask;
            if (visibility == TypeAttributes.Public)
            {
                return true;
            }

            if (visibility != TypeAttributes.NestedPublic || _NextDeclaring(reader, current,
                ref steps) is not { } declaring)
            {
                return false;
            }

            current = declaring;
        }
    }

    /// <summary>The declaring type of a nested type, with the bound that ends a cyclic nesting.</summary>
    /// <param name="reader">The metadata.</param>
    /// <param name="type">The type whose declaring type is wanted.</param>
    /// <param name="steps">Steps taken so far in this walk; incremented here.</param>
    /// <returns>The declaring type; <see langword="null"/> for a top-level type.</returns>
    /// <exception cref="BadImageFormatException">More steps than type definitions: the nesting is a cycle.</exception>
    private static TypeDefinition? _NextDeclaring(MetadataReader reader, TypeDefinition type, ref int steps)
    {
        TypeDefinitionHandle declaring = type.GetDeclaringType();
        if (declaring.IsNil)
        {
            return null;
        }

        // Invariant: a real chain visits each type definition at most once, so it ends within TypeDefinitions.Count
        // steps.
        if (++steps > reader.TypeDefinitions.Count)
        {
            throw new BadImageFormatException("The nesting of a type does not end.");
        }

        return reader.GetTypeDefinition(declaring);
    }

    #endregion

    #region Version and licenses

    /// <summary>
    /// The informational version cut at the first <c>+</c>; without the attribute or with an unreadable one the
    /// assembly version
    /// <c>major.minor.build</c>.
    /// </summary>
    /// <param name="reader">The metadata.</param>
    /// <param name="ceiling">The metadata ceiling.</param>
    /// <param name="versionSize">The blob size of the attribute; -1 without it.</param>
    /// <param name="overLimit">Set when the blob is over the ceiling.</param>
    /// <returns>The version text as the plugin wrote it; the scanner judges it.</returns>
    private static string _ReadVersion(MetadataReader reader, long ceiling, out long versionSize, ref bool overLimit)
    {
        versionSize = -1;
        AssemblyDefinition assembly = reader.GetAssemblyDefinition();
        Version fallback = assembly.Version;
        string assemblyVersion = Invariant($"{fallback.Major}.{fallback.Minor}.{fallback.Build}");
        foreach (CustomAttributeHandle handle in assembly.GetCustomAttributes())
        {
            CustomAttribute attribute = reader.GetCustomAttribute(handle);
            if (attribute.Constructor.Kind != HandleKind.MemberReference)
            {
                continue;
            }

            MemberReference constructor = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
            if (constructor.Parent.Kind != HandleKind.TypeReference)
            {
                continue;
            }

            TypeReference type = reader.GetTypeReference((TypeReferenceHandle)constructor.Parent);
            if (!reader.StringComparer.Equals(type.Name, nameof(AssemblyInformationalVersionAttribute))
                || !reader.StringComparer.Equals(type.Namespace, typeof(AssemblyInformationalVersionAttribute)
                    .Namespace!)) // Non-null: System.Reflection.
            {
                continue;
            }

            versionSize = reader.GetBlobReader(attribute.Value).Length;
            if (versionSize > ceiling)
            {
                overLimit = true;
                return assemblyVersion;
            }

            string?[] values = [null];
            if (!_TryReadStrings(attribute, 1, values) || values[0] is not string text)
            {
                return assemblyVersion;
            }

            int plus = text.IndexOf('+', StringComparison.Ordinal);
            return plus < 0
                ? text
                : text[..plus];
        }

        return assemblyVersion;
    }

    /// <summary>
    /// Reads the embedded license inventory from the resources directory of the CLI header without loading the
    /// assembly.
    /// </summary>
    /// <param name="pe">The PE reader (headers).</param>
    /// <param name="reader">The metadata.</param>
    /// <param name="stream">The file stream, left open by the PE reader.</param>
    /// <param name="ceiling">The metadata ceiling.</param>
    /// <param name="overLimit">Set when the resource is over the ceiling.</param>
    /// <returns>The resource size (-1 without one), the problem, and the inventory.</returns>
    /// <remarks>
    /// Security: the resource length is an untrusted size field. It is validated against the directory before anything
    /// is
    /// read, refused above the ceiling before the bytes are read, and the read is a window of exactly that size; the
    /// whole
    /// resource is never read to measure it.
    /// </remarks>
    private static (long Size, string? Problem, LicenseInventory? Licenses) _ReadLicenses(PEReader pe,
        MetadataReader reader, Stream stream,
        long ceiling, ref bool overLimit)
    {
        // ECMA-335 II.24.2.4: the CLI header's Resources directory holds, per embedded resource, a 4-byte little-endian
        // length and
        // the bytes, at ManifestResource.Offset from the start of the directory.
        foreach (ManifestResourceHandle handle in reader.ManifestResources)
        {
            ManifestResource resource = reader.GetManifestResource(handle);
            if (!resource.Implementation.IsNil || !reader.StringComparer.Equals(resource.Name, LicenseInventory
                .ResourceName))
            {
                continue;
            }

            DirectoryEntry directory = pe.PEHeaders.CorHeader?.ResourcesDirectory ?? default;
            if (directory.Size < 4 || !pe.PEHeaders.TryGetDirectoryOffset(directory, out int directoryStart)
                || resource.Offset < 0 || resource.Offset > directory.Size - 4)
            {
                return (-1, "the license inventory resource lies outside the resources directory", null);
            }

            Span<byte> prefix = stackalloc byte[4];
            stream.Position = directoryStart + resource.Offset;
            stream.ReadExactly(prefix);
            long size = BinaryPrimitives.ReadUInt32LittleEndian(prefix);
            if (size > directory.Size - resource.Offset - 4)
            {
                return (-1, "the license inventory resource is longer than the resources directory", null);
            }

            if (size > ceiling)
            {
                // Refused before the bytes are read: the limit protects the read itself.
                overLimit = true;
                return (size, null, null);
            }

            using BoundedReadStream window = new(stream, size);
            return LicenseInventory.TryRead(window, Math.Max(1, size), out LicenseInventory? inventory,
                out string? problem)
                ? (size, null, inventory)
                : (size, "the license inventory cannot be read: " + problem, null);
        }

        return (-1, null, null);
    }

    #endregion
}

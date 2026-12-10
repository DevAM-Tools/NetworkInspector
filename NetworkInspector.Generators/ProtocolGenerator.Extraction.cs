// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Generators;

/// <summary>
/// Symbol traversal and metadata extraction for <see cref="ProtocolGenerator"/>.
/// All public attribute payloads are extracted from <see cref="INamedTypeSymbol"/> /
/// <see cref="IFieldSymbol"/> in this partial.
/// </summary>
public sealed partial class ProtocolGenerator
{
    #region Extraction

    /// <summary>
    /// Extracts all protocol metadata from a <c>[Protocol]</c>-annotated class symbol.
    /// Returns <see langword="null"/> only when the <c>[Protocol]</c> attribute itself is
    /// missing or its mandatory constructor arguments are absent; all other errors are
    /// captured as <see cref="DiagnosticInfo"/> entries inside the returned <see cref="ProtocolInfo"/>.
    /// </summary>
    private static ProtocolInfo? _ExtractProtocolInfo(INamedTypeSymbol classSymbol, LocationInfo classLocation)
    {
        List<DiagnosticInfo> diagnostics = [];

        // Structural validation — emit diagnostics then bail; generated code would be invalid.
        if (classSymbol.TypeParameters.Length > 0)
        {
            diagnostics.Add(new DiagnosticInfo(_DiagGenericProtocol, classSymbol.Name));
        }

        if (classSymbol.ContainingType is not null)
        {
            diagnostics.Add(new DiagnosticInfo(_DiagNestedProtocol, classSymbol.Name));
        }

        if (classSymbol.ContainingNamespace.IsGlobalNamespace)
        {
            diagnostics.Add(new DiagnosticInfo(_DiagGlobalNamespace, classSymbol.Name));
        }

        // NIGEN012: every declaration must be 'partial' so the generated companion file can
        // contribute additional members without producing CS0260 from the generated source.
        if (!_IsDeclaredPartial(classSymbol))
        {
            diagnostics.Add(new DiagnosticInfo(_DiagNotPartial, classSymbol.Name));
        }

        if (diagnostics.Count > 0)
        {
            string ns = classSymbol.ContainingNamespace.IsGlobalNamespace
                ? "<global>"
                : classSymbol.ContainingNamespace.ToDisplayString();
            return new ProtocolInfo(ns, classSymbol.Name, "", "", null, [], [], [], [], [], [], diagnostics,
                classLocation);
        }

        // Extract [Protocol] constructor arguments
        string? protocolName = null;
        string? uiName = null;
        string? description = null;

        foreach (AttributeData attr in classSymbol.GetAttributes())
        {
            if (attr.AttributeClass?.ToDisplayString() != _FqnProtocolAttribute)
            {
                continue;
            }

            if (attr.ConstructorArguments.Length >= 2)
            {
                protocolName = attr.ConstructorArguments[0].Value as string;
                uiName = attr.ConstructorArguments[1].Value as string;
            }

            foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
            {
                if (named.Key == "Description")
                {
                    description = named.Value.Value as string;
                }
            }

            break; // Only the first [Protocol] attribute matters.
        }

        if (protocolName is null || uiName is null)
        {
            return null;
        }

        // NIGEN004: validate the protocol name; an invalid name would flow into generated
        // identifiers and break compilation downstream.
        if (!_IsValidGroupOrTableName(protocolName))
        {
            diagnostics.Add(new DiagnosticInfo(_DiagInvalidIdentifierName, protocolName));
        }

        string namespaceName = classSymbol.ContainingNamespace.ToDisplayString();
        string className = classSymbol.Name;

        List<TableRegistration> tableRegistrations = _ExtractTableRegistrations(classSymbol, className, diagnostics);

        List<FieldInfo> fields = [];
        List<ProtocolTableInfo> protocolTables = [];
        List<UsesTableInfo> usesTables = [];
        List<SettingInfo> settings = [];
        HashSet<string> indexGroupSet = [];
        List<string> indexGroups = [];

        _ExtractFieldsTablesSettings(classSymbol, className, fields, protocolTables, usesTables, settings,
            indexGroupSet, indexGroups, diagnostics);
        _ValidateDuplicates(className, fields, settings, protocolTables, diagnostics);

        // Sort index groups lexicographically so the generated output is deterministic regardless
        // of field declaration order in the source file. This matters for reproducible builds and
        // makes diff-reviews stable.
        indexGroups.Sort(StringComparer.Ordinal);

        return new ProtocolInfo(
            namespaceName, className, protocolName, uiName, description,
            fields, protocolTables, usesTables, settings, tableRegistrations, indexGroups, diagnostics, classLocation);
    }

    /// <summary>Extracts class-level [RegisterAt*Table] attributes into <see cref="TableRegistration"/>
    /// entries.</summary>
    private static List<TableRegistration> _ExtractTableRegistrations(INamedTypeSymbol classSymbol, string className,
        List<DiagnosticInfo> diagnostics)
    {
        List<TableRegistration> registrations = [];

        foreach (AttributeData attr in classSymbol.GetAttributes())
        {
            string? fqn = attr.AttributeClass?.ToDisplayString();

            if (fqn == _FqnRegisterAtTableAttribute)
            {
                if (attr.ConstructorArguments.Length < 2)
                {
                    diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, "RegisterAtTable", className, className));
                    continue;
                }
                if (attr.ConstructorArguments[0].Value is not string table)
                {
                    diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, "RegisterAtTable", className, className));
                    continue;
                }
                ulong key = _TryToUInt64(attr.ConstructorArguments[1].Value);
                registrations.Add(new TableRegistration(table, key));
            }
            else if (fqn == _FqnRegisterAtStringTableAttribute)
            {
                if (attr.ConstructorArguments.Length < 2)
                {
                    diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, "RegisterAtStringTable", className, className));
                    continue;
                }
                if (attr.ConstructorArguments[0].Value is not string table
                    || attr.ConstructorArguments[1].Value is not string key)
                {
                    diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, "RegisterAtStringTable", className, className));
                    continue;
                }
                registrations.Add(new TableRegistration(table, key));
            }
            else if (fqn == _FqnRegisterAtBoolTableAttribute)
            {
                if (attr.ConstructorArguments.Length < 2)
                {
                    diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, "RegisterAtBoolTable", className, className));
                    continue;
                }
                string? tableMaybe = attr.ConstructorArguments[0].Value as string;
                object? keyObj = attr.ConstructorArguments[1].Value;
                if (keyObj is not bool boolKey)
                {
                    diagnostics.Add(new DiagnosticInfo(_DiagInvalidBoolKey, tableMaybe ?? "", className));
                    continue;
                }

                if (tableMaybe is null)
                {
                    diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, "RegisterAtBoolTable", className, className));
                    continue;
                }
                registrations.Add(new TableRegistration(tableMaybe, boolKey));
            }
            else if (fqn == _FqnRegisterAtBytesTableAttribute)
            {
                if (attr.ConstructorArguments.Length < 2)
                {
                    diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, "RegisterAtBytesTable", className, className));
                    continue;
                }
                if (attr.ConstructorArguments[0].Value is not string table
                    || attr.ConstructorArguments[1].Kind != TypedConstantKind.Array)
                {
                    diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, "RegisterAtBytesTable", className, className));
                    continue;
                }
                ImmutableArray<TypedConstant> values = attr.ConstructorArguments[1].Values;
                byte[] keyBytes = new byte[values.Length];
                for (int i = 0; i < values.Length; i++)
                {
                    keyBytes[i] = values[i].Value is byte b ? b : (byte)_TryToUInt64(values[i].Value);
                }

                registrations.Add(TableRegistration.ForBytes(table, _BytesToHex(keyBytes)));
            }
            else if (fqn == _FqnRegisterAtAnyTableAttribute)
            {
                if (attr.ConstructorArguments.Length < 1)
                {
                    diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, "RegisterAtAnyTable", className, className));
                    continue;
                }
                if (attr.ConstructorArguments[0].Value is not string table)
                {
                    diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, "RegisterAtAnyTable", className, className));
                    continue;
                }
                registrations.Add(new TableRegistration(table));
            }
        }

        return registrations;
    }

    /// <summary>
    /// Iterates all instance fields of the class and populates fields, protocol tables,
    /// uses-table references, settings, and index groups.
    /// Attribute FQN comparison prevents name-hijacking from attributes in other namespaces.
    /// </summary>
    private static void _ExtractFieldsTablesSettings(
        INamedTypeSymbol classSymbol,
        string className,
        List<FieldInfo> fields,
        List<ProtocolTableInfo> protocolTables,
        List<UsesTableInfo> usesTables,
        List<SettingInfo> settings,
        HashSet<string> indexGroupSet,
        List<string> indexGroups,
        List<DiagnosticInfo> diagnostics)
    {
        foreach (ISymbol member in classSymbol.GetMembers())
        {
            if (member is not IFieldSymbol fieldSymbol)
            {
                continue;
            }

            foreach (AttributeData attr in fieldSymbol.GetAttributes())
            {
                string? fqn = attr.AttributeClass?.ToDisplayString();
                if (fqn is null)
                {
                    continue;
                }

                string attrShortName = attr.AttributeClass!.Name;

                // Field attributes: namespace prefix ensures we only process our own.
                if (fqn.StartsWith(_FqnNs, StringComparison.Ordinal)
                    && attrShortName.EndsWith(_FieldAttributeSuffix, StringComparison.Ordinal))
                {
                    FieldInfo? fi = _ExtractFieldInfo(fieldSymbol, attr, attrShortName, className, diagnostics);
                    if (fi is not null)
                    {
                        FieldInfo fieldInfo = fi.Value;
                        fields.Add(fieldInfo);
                        if (fieldInfo.IndexGroup is not null && indexGroupSet.Add(fieldInfo.IndexGroup))
                        {
                            indexGroups.Add(fieldInfo.IndexGroup);
                        }
                    }
                }
                else if (fqn == _FqnProtocolTableU64Attribute)
                {
                    ProtocolTableInfo? ti = _ExtractProtocolTableInfo(fieldSymbol, attr, "U64", className, diagnostics);
                    if (ti is not null)
                    {
                        protocolTables.Add(ti.Value);
                    }
                }
                else if (fqn == _FqnProtocolTableStringAttribute)
                {
                    ProtocolTableInfo? ti = _ExtractProtocolTableInfo(fieldSymbol, attr, "String", className, diagnostics);
                    if (ti is not null)
                    {
                        protocolTables.Add(ti.Value);
                    }
                }
                else if (fqn == _FqnProtocolTableBytesAttribute)
                {
                    ProtocolTableInfo? ti = _ExtractProtocolTableInfo(fieldSymbol, attr, "Bytes", className, diagnostics);
                    if (ti is not null)
                    {
                        protocolTables.Add(ti.Value);
                    }
                }
                else if (fqn == _FqnProtocolTableBoolAttribute)
                {
                    ProtocolTableInfo? ti = _ExtractProtocolTableInfo(fieldSymbol, attr, "Bool", className, diagnostics);
                    if (ti is not null)
                    {
                        protocolTables.Add(ti.Value);
                    }
                }
                else if (fqn == _FqnProtocolTableAnyAttribute)
                {
                    ProtocolTableInfo? ti = _ExtractProtocolTableInfo(fieldSymbol, attr, "Any", className, diagnostics);
                    if (ti is not null)
                    {
                        protocolTables.Add(ti.Value);
                    }
                }
                else if (fqn == _FqnUsesTableAttribute)
                {
                    if (attr.ConstructorArguments.Length < 1)
                    {
                        diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, "UsesTableAttribute", fieldSymbol.Name,
                            className));
                    }
                    else if (attr.ConstructorArguments[0].Value is string tableName)
                    {
                        usesTables.Add(new UsesTableInfo(fieldSymbol.Name, tableName));
                    }
                    else
                    {
                        diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, "UsesTableAttribute", fieldSymbol.Name,
                            className));
                    }
                }
                else if (fqn == _FqnBoolSettingAttribute)
                {
                    SettingInfo? si = _ExtractBoolSettingInfo(fieldSymbol, attr, className, diagnostics);
                    if (si is not null)
                    {
                        settings.Add(si.Value);
                    }
                }
                else if (fqn == _FqnStringSettingAttribute)
                {
                    SettingInfo? si = _ExtractStringSettingInfo(fieldSymbol, attr, className, diagnostics);
                    if (si is not null)
                    {
                        settings.Add(si.Value);
                    }
                }
                else if (fqn == _FqnPathSettingAttribute)
                {
                    SettingInfo? si = _ExtractPathSettingInfo(fieldSymbol, attr, className, diagnostics);
                    if (si is not null)
                    {
                        settings.Add(si.Value);
                    }
                }
                else if (fqn == _FqnPathArraySettingAttribute)
                {
                    SettingInfo? si = _ExtractPathArraySettingInfo(fieldSymbol, attr, className, diagnostics);
                    if (si is not null)
                    {
                        settings.Add(si.Value);
                    }
                }
                else if (fqn == _FqnF64SettingAttribute)
                {
                    SettingInfo? si = _ExtractF64SettingInfo(fieldSymbol, attr, className, diagnostics);
                    if (si is not null)
                    {
                        settings.Add(si.Value);
                    }
                }
                else if (fqn == _FqnU64SettingAttribute)
                {
                    SettingInfo? si = _ExtractU64SettingInfo(fieldSymbol, attr, className, diagnostics);
                    if (si is not null)
                    {
                        settings.Add(si.Value);
                    }
                }
                else if (fqn == _FqnI64SettingAttribute)
                {
                    SettingInfo? si = _ExtractI64SettingInfo(fieldSymbol, attr, className, diagnostics);
                    if (si is not null)
                    {
                        settings.Add(si.Value);
                    }
                }
                else if (fqn == _FqnBytesSettingAttribute)
                {
                    SettingInfo? si = _ExtractBytesSettingInfo(fieldSymbol, attr, className, diagnostics);
                    if (si is not null)
                    {
                        settings.Add(si.Value);
                    }
                }
                else if (fqn == _FqnEnumSettingAttribute)
                {
                    SettingInfo? si = _ExtractEnumSettingInfo(fieldSymbol, attr, className, diagnostics);
                    if (si is not null)
                    {
                        settings.Add(si.Value);
                    }
                }
                else if (fqn == _FqnBoolArraySettingAttribute)
                {
                    SettingInfo? si = _ExtractBoolArraySettingInfo(fieldSymbol, attr, className, diagnostics);
                    if (si is not null)
                    {
                        settings.Add(si.Value);
                    }
                }
                else if (fqn == _FqnStringArraySettingAttribute)
                {
                    SettingInfo? si = _ExtractStringArraySettingInfo(fieldSymbol, attr, className, diagnostics);
                    if (si is not null)
                    {
                        settings.Add(si.Value);
                    }
                }
                else if (fqn == _FqnF64ArraySettingAttribute)
                {
                    SettingInfo? si = _ExtractF64ArraySettingInfo(fieldSymbol, attr, className, diagnostics);
                    if (si is not null)
                    {
                        settings.Add(si.Value);
                    }
                }
                else if (fqn == _FqnU64ArraySettingAttribute)
                {
                    SettingInfo? si = _ExtractU64ArraySettingInfo(fieldSymbol, attr, className, diagnostics);
                    if (si is not null)
                    {
                        settings.Add(si.Value);
                    }
                }
                else if (fqn == _FqnI64ArraySettingAttribute)
                {
                    SettingInfo? si = _ExtractI64ArraySettingInfo(fieldSymbol, attr, className, diagnostics);
                    if (si is not null)
                    {
                        settings.Add(si.Value);
                    }
                }
            }
        }
    }

    /// <summary>Extracts a single field's metadata from a recognized <c>[*Field]</c> attribute.</summary>
    private static FieldInfo? _ExtractFieldInfo(
        IFieldSymbol fieldSymbol, AttributeData attr, string attrShortName, string className,
            List<DiagnosticInfo> diagnostics)
    {
        if (attr.ConstructorArguments.Length < 2)
        {
            diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, attrShortName, fieldSymbol.Name,
                className));
            return null;
        }

        if (attr.ConstructorArguments[0].Value is not string name
            || attr.ConstructorArguments[1].Value is not string uiName)
        {
            diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, attrShortName, fieldSymbol.Name,
                className));
            return null;
        }

        // NIGEN004: field names participate in generated identifier construction.
        if (!_IsValidGroupOrTableName(name))
        {
            diagnostics.Add(new DiagnosticInfo(_DiagInvalidIdentifierName, name));
        }

        string? indexGroup = null;
        string? desc = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "IndexGroup")
            {
                string? raw = named.Value.Value as string;
                // Treat empty/whitespace as "not set" to avoid generating an empty identifier.
                indexGroup = string.IsNullOrWhiteSpace(raw) ? null : raw;
            }
            else if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
        }

        // Validate that the index group name only contains safe identifier characters.
        if (indexGroup is not null && !_IsValidGroupOrTableName(indexGroup))
        {
            diagnostics.Add(new DiagnosticInfo(_DiagInvalidIdentifierName, indexGroup!));
            indexGroup = null; // Drop rather than generate an invalid C# identifier.
        }

        // Map attribute short name to a fully-qualified FieldType enum member.
        // Only matches attributes that passed the namespace prefix check in the caller.
        bool isKnown = true;
        string fieldType = attrShortName switch
        {
            "NoneFieldAttribute" => Invariant($"{_GloFieldType}.None"),
            "I64FieldAttribute" => Invariant($"{_GloFieldType}.I64"),
            "U64FieldAttribute" => Invariant($"{_GloFieldType}.U64"),
            "F64FieldAttribute" => Invariant($"{_GloFieldType}.F64"),
            "StringFieldAttribute" => Invariant($"{_GloFieldType}.String"),
            "BytesFieldAttribute" => Invariant($"{_GloFieldType}.Bytes"),
            "MacFieldAttribute" => Invariant($"{_GloFieldType}.MacAddress"),
            "IPv4FieldAttribute" => Invariant($"{_GloFieldType}.IPv4Address"),
            "IPv6FieldAttribute" => Invariant($"{_GloFieldType}.IPv6Address"),
            "Eui64FieldAttribute" => Invariant($"{_GloFieldType}.Eui64"),
            "UuidFieldAttribute" => Invariant($"{_GloFieldType}.Uuid"),
            "TimestampFieldAttribute" => Invariant($"{_GloFieldType}.Timestamp"),
            "BoolFieldAttribute" => Invariant($"{_GloFieldType}.Bool"),
            _ => _SetUnknown(out isKnown, Invariant($"{_GloFieldType}.None"))
        };

        if (!isKnown)
        {
            diagnostics.Add(new DiagnosticInfo(_DiagUnknownFieldAttribute, attrShortName, fieldSymbol.Name, className));
        }

        return new FieldInfo(fieldSymbol.Name, name, uiName, fieldType, indexGroup, desc);
    }

    /// <summary>Extracts a protocol-table descriptor for the given key type.</summary>
    private static ProtocolTableInfo? _ExtractProtocolTableInfo(
        IFieldSymbol fieldSymbol, AttributeData attr, string keyType, string className,
            List<DiagnosticInfo> diagnostics)
    {
        string attrShortName = Invariant($"ProtocolTable{keyType}Attribute");
        if (attr.ConstructorArguments.Length < 2)
        {
            diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, attrShortName, fieldSymbol.Name,
                className));
            return null;
        }

        if (attr.ConstructorArguments[0].Value is not string name
            || attr.ConstructorArguments[1].Value is not string uiName)
        {
            diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, attrShortName, fieldSymbol.Name,
                className));
            return null;
        }

        string? desc = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
        }

        return new ProtocolTableInfo(fieldSymbol.Name, name, uiName, keyType, desc);
    }

    /// <summary>
    /// Validates the three mandatory positional string arguments — <c>name</c>, <c>uiName</c> and
    /// <c>groupName</c> — shared by every <c>[*Setting]</c> attribute. On any failure a single
    /// payload-incomplete diagnostic is appended and the method returns <see langword="false"/> so
    /// each <c>Extract*SettingInfo</c> method can bail out uniformly instead of repeating the guard.
    /// </summary>
    /// <remarks>
    /// The original per-method code emitted the same diagnostic from two separate branches (argument
    /// count and type pattern); collapsing them here is behaviour-preserving because the same single
    /// diagnostic is still added exactly once per malformed attribute.
    /// </remarks>
    private static bool _TryExtractSettingHeader(
        IFieldSymbol fieldSymbol, AttributeData attr, string attributeName, string className,
        List<DiagnosticInfo> diagnostics, out string name, out string uiName, out string groupName)
    {
        if (attr.ConstructorArguments.Length < 3
            || attr.ConstructorArguments[0].Value is not string parsedName
            || attr.ConstructorArguments[1].Value is not string parsedUiName
            || attr.ConstructorArguments[2].Value is not string parsedGroupName)
        {
            diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, attributeName, fieldSymbol.Name,
                className));
            name = uiName = groupName = "";
            return false;
        }

        name = parsedName;
        uiName = parsedUiName;
        groupName = parsedGroupName;
        return true;
    }

    /// <summary>Extracts a <c>[BoolSetting]</c> descriptor.</summary>
    private static SettingInfo? _ExtractBoolSettingInfo(IFieldSymbol fieldSymbol, AttributeData attr, string className,
        List<DiagnosticInfo> diagnostics)
    {
        if (!_TryExtractSettingHeader(fieldSymbol, attr, "BoolSettingAttribute", className, diagnostics,
            out string name, out string uiName, out string groupName))
        {
            return null;
        }

        bool defaultValue = false;
        string? desc = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "Default" && named.Value.Value is bool b)
            {
                defaultValue = b;
            }
            else if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
        }

        return new SettingInfo(fieldSymbol.Name, name, uiName, groupName, "Bool",
            defaultValue.ToString().ToLowerInvariant(), desc);
    }

    /// <summary>Extracts a <c>[StringSetting]</c> descriptor.</summary>
    private static SettingInfo? _ExtractStringSettingInfo(IFieldSymbol fieldSymbol, AttributeData attr,
        string className, List<DiagnosticInfo> diagnostics)
    {
        if (!_TryExtractSettingHeader(fieldSymbol, attr, "StringSettingAttribute", className, diagnostics,
            out string name, out string uiName, out string groupName))
        {
            return null;
        }

        string defaultValue = "";
        string? desc = null;
        string? placeholder = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "Default" && named.Value.Value is string s)
            {
                defaultValue = s;
            }
            else if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
            else if (named.Key == "Placeholder")
            {
                placeholder = named.Value.Value as string;
            }
        }

        placeholder = _ValidatePlaceholder(placeholder, name, className, diagnostics);
        return new SettingInfo(fieldSymbol.Name, name, uiName, groupName, "String", defaultValue, desc,
            Placeholder: placeholder);
    }

    /// <summary>Extracts a <c>[PathSetting]</c> descriptor.</summary>
    private static SettingInfo? _ExtractPathSettingInfo(IFieldSymbol fieldSymbol, AttributeData attr,
        string className, List<DiagnosticInfo> diagnostics)
    {
        if (!_TryExtractSettingHeader(fieldSymbol, attr, "PathSettingAttribute", className, diagnostics,
            out string name, out string uiName, out string groupName))
        {
            return null;
        }

        if (attr.ConstructorArguments.Length < 4 || attr.ConstructorArguments[3].Value is not { } kindRaw)
        {
            diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, "PathSettingAttribute",
                fieldSymbol.Name, className));
            return null;
        }

        string? pathKind = _PathKindName(kindRaw);
        if (pathKind is null)
        {
            diagnostics.Add(new DiagnosticInfo(_DiagInvalidPathSettingKind, "PathSettingAttribute",
                fieldSymbol.Name, className));
            return null;
        }

        string defaultValue = "";
        string? filtersExpr = null;
        bool allowRelative = false;
        string? desc = null;
        string? placeholder = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "Default" && named.Value.Value is string s)
            {
                defaultValue = s;
            }
            else if (named.Key == "Filters" && !named.Value.IsNull)
            {
                string? formatted = _TryFormatAndValidatePathFilters(
                    named.Value, pathKind, "PathSettingAttribute", fieldSymbol.Name, className, diagnostics);
                if (formatted is null)
                {
                    return null;
                }

                filtersExpr = formatted;
            }
            else if (named.Key == "AllowRelative" && named.Value.Value is bool ar)
            {
                allowRelative = ar;
            }
            else if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
            else if (named.Key == "Placeholder")
            {
                placeholder = named.Value.Value as string;
            }
        }

        placeholder = _ValidatePlaceholder(placeholder, name, className, diagnostics);
        return new SettingInfo(fieldSymbol.Name, name, uiName, groupName, "Path", defaultValue, desc,
            PathKind: pathKind, PathFilters: filtersExpr, AllowRelative: allowRelative, Placeholder: placeholder);
    }

    /// <summary>Extracts a <c>[PathArraySetting]</c> descriptor.</summary>
    private static SettingInfo? _ExtractPathArraySettingInfo(IFieldSymbol fieldSymbol, AttributeData attr,
        string className, List<DiagnosticInfo> diagnostics)
    {
        if (!_TryExtractSettingHeader(fieldSymbol, attr, "PathArraySettingAttribute", className, diagnostics,
            out string name, out string uiName, out string groupName))
        {
            return null;
        }

        if (attr.ConstructorArguments.Length < 4 || attr.ConstructorArguments[3].Value is not { } kindRaw)
        {
            diagnostics.Add(new DiagnosticInfo(_DiagAttributePayloadIncomplete, "PathArraySettingAttribute",
                fieldSymbol.Name, className));
            return null;
        }

        string? pathKind = _PathKindName(kindRaw);
        if (pathKind is null)
        {
            diagnostics.Add(new DiagnosticInfo(_DiagInvalidPathSettingKind, "PathArraySettingAttribute",
                fieldSymbol.Name, className));
            return null;
        }

        string defaultExpr = "global::System.Array.Empty<string>()";
        string? filtersExpr = null;
        string? desc = null;
        string? placeholder = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "Default" && !named.Value.IsNull)
            {
                string? formatted = _TryFormatStringArrayLiteral(
                    named.Value, "PathArraySettingAttribute", fieldSymbol.Name, className, diagnostics);
                if (formatted is null)
                {
                    return null;
                }

                defaultExpr = formatted;
            }
            else if (named.Key == "Filters" && !named.Value.IsNull)
            {
                string? formatted = _TryFormatAndValidatePathFilters(
                    named.Value, pathKind, "PathArraySettingAttribute", fieldSymbol.Name, className, diagnostics);
                if (formatted is null)
                {
                    return null;
                }

                filtersExpr = formatted;
            }
            else if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
            else if (named.Key == "Placeholder")
            {
                placeholder = named.Value.Value as string;
            }
        }

        placeholder = _ValidatePlaceholder(placeholder, name, className, diagnostics);
        return new SettingInfo(fieldSymbol.Name, name, uiName, groupName, "PathArray", defaultExpr, desc,
            PathKind: pathKind, PathFilters: filtersExpr, AllowRelative: false, Placeholder: placeholder);
    }

    /// <summary>Maps a <c>SettingPathKind</c> numeric value to its enum member name.</summary>
    private static string? _PathKindName(object raw) => _TryToUInt64(raw) switch
    {
        0 => "ExistingFile",
        1 => "NewFile",
        2 => "Folder",
        3 => "FileOrFolder",
        _ => null,
    };

    /// <summary>Extracts an <c>[F64Setting]</c> descriptor.</summary>
    private static SettingInfo? _ExtractF64SettingInfo(IFieldSymbol fieldSymbol, AttributeData attr, string className,
        List<DiagnosticInfo> diagnostics)
    {
        if (!_TryExtractSettingHeader(fieldSymbol, attr, "F64SettingAttribute", className, diagnostics,
            out string name, out string uiName, out string groupName))
        {
            return null;
        }

        double defaultValue = 0.0;
        double min = double.NaN;
        double max = double.NaN;
        string? desc = null;
        string? placeholder = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "Default" && named.Value.Value is double d)
            {
                defaultValue = d;
            }
            else if (named.Key == "Min" && named.Value.Value is double dMin)
            {
                min = dMin;
            }
            else if (named.Key == "Max" && named.Value.Value is double dMax)
            {
                max = dMax;
            }
            else if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
            else if (named.Key == "Placeholder")
            {
                placeholder = named.Value.Value as string;
            }
        }

        placeholder = _ValidatePlaceholder(placeholder, name, className, diagnostics);
        string defaultStr = defaultValue.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        string? minStr = double.IsNaN(min) ? null : min.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        string? maxStr = double.IsNaN(max) ? null : max.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

        return new SettingInfo(fieldSymbol.Name, name, uiName, groupName, "F64", defaultStr, desc, minStr, maxStr,
            Placeholder: placeholder);
    }

    /// <summary>Extracts a <c>[U64Setting]</c> descriptor.</summary>
    private static SettingInfo? _ExtractU64SettingInfo(IFieldSymbol fieldSymbol, AttributeData attr, string className,
        List<DiagnosticInfo> diagnostics)
    {
        if (!_TryExtractSettingHeader(fieldSymbol, attr, "U64SettingAttribute", className, diagnostics,
            out string name, out string uiName, out string groupName))
        {
            return null;
        }

        ulong defaultValue = 0;
        bool hasMin = false;
        ulong min = 0;
        bool hasMax = false;
        ulong max = 0;
        string? desc = null;
        string? placeholder = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "Default")
            {
                defaultValue = _TryToUInt64(named.Value.Value);
            }
            else if (named.Key == "HasMin" && named.Value.Value is bool bMin)
            {
                hasMin = bMin;
            }
            else if (named.Key == "HasMax" && named.Value.Value is bool bMax)
            {
                hasMax = bMax;
            }
            else if (named.Key == "Min")
            {
                min = _TryToUInt64(named.Value.Value);
            }
            else if (named.Key == "Max")
            {
                max = _TryToUInt64(named.Value.Value);
            }
            else if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
            else if (named.Key == "Placeholder")
            {
                placeholder = named.Value.Value as string;
            }
        }

        placeholder = _ValidatePlaceholder(placeholder, name, className, diagnostics);
        string defaultStr = defaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string? minStr = hasMin ? min.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        string? maxStr = hasMax ? max.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;

        return new SettingInfo(fieldSymbol.Name, name, uiName, groupName, "U64", defaultStr, desc, minStr, maxStr,
            Placeholder: placeholder);
    }

    /// <summary>Extracts an <c>[I64Setting]</c> descriptor.</summary>
    private static SettingInfo? _ExtractI64SettingInfo(IFieldSymbol fieldSymbol, AttributeData attr, string className,
        List<DiagnosticInfo> diagnostics)
    {
        if (!_TryExtractSettingHeader(fieldSymbol, attr, "I64SettingAttribute", className, diagnostics,
            out string name, out string uiName, out string groupName))
        {
            return null;
        }

        long defaultValue = 0;
        bool hasMin = false;
        long min = 0;
        bool hasMax = false;
        long max = 0;
        string? desc = null;
        string? placeholder = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "Default")
            {
                defaultValue = _TryToInt64(named.Value.Value);
            }
            else if (named.Key == "HasMin" && named.Value.Value is bool bMin)
            {
                hasMin = bMin;
            }
            else if (named.Key == "HasMax" && named.Value.Value is bool bMax)
            {
                hasMax = bMax;
            }
            else if (named.Key == "Min")
            {
                min = _TryToInt64(named.Value.Value);
            }
            else if (named.Key == "Max")
            {
                max = _TryToInt64(named.Value.Value);
            }
            else if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
            else if (named.Key == "Placeholder")
            {
                placeholder = named.Value.Value as string;
            }
        }

        placeholder = _ValidatePlaceholder(placeholder, name, className, diagnostics);
        string defaultStr = defaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string? minStr = hasMin ? min.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        string? maxStr = hasMax ? max.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;

        return new SettingInfo(fieldSymbol.Name, name, uiName, groupName, "I64", defaultStr, desc, minStr, maxStr,
            Placeholder: placeholder);
    }

    /// <summary>Extracts a <c>[BytesSetting]</c> descriptor and validates <c>DefaultHex</c>.</summary>
    private static SettingInfo? _ExtractBytesSettingInfo(IFieldSymbol fieldSymbol, AttributeData attr, string className,
        List<DiagnosticInfo> diagnostics)
    {
        if (!_TryExtractSettingHeader(fieldSymbol, attr, "BytesSettingAttribute", className, diagnostics,
            out string name, out string uiName, out string groupName))
        {
            return null;
        }

        string defaultHex = "";
        string? desc = null;
        string? placeholder = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "DefaultHex" && named.Value.Value is string hex)
            {
                defaultHex = hex;
            }
            else if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
            else if (named.Key == "Placeholder")
            {
                placeholder = named.Value.Value as string;
            }
        }

        if (!string.IsNullOrEmpty(defaultHex))
        {
            if (defaultHex.Length % 2 != 0 || !_IsValidHex(defaultHex))
            {
                diagnostics.Add(new DiagnosticInfo(_DiagInvalidBytesDefaultHex, defaultHex, name, className));
                defaultHex = ""; // Fall back to empty array.
            }
        }

        placeholder = _ValidatePlaceholder(placeholder, name, className, diagnostics);
        return new SettingInfo(fieldSymbol.Name, name, uiName, groupName, "Bytes", defaultHex, desc,
            Placeholder: placeholder);
    }

    /// <summary>Extracts an <c>[EnumSetting]</c> descriptor; pre-formats the allowed-values tuple list.</summary>
    private static SettingInfo? _ExtractEnumSettingInfo(IFieldSymbol fieldSymbol, AttributeData attr, string className,
        List<DiagnosticInfo> diagnostics)
    {
        if (!_TryExtractSettingHeader(fieldSymbol, attr, "EnumSettingAttribute", className, diagnostics,
            out string name, out string uiName, out string groupName))
        {
            return null;
        }

        ulong defaultValue = 0;
        string allowedValues = "";
        string? desc = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "Default")
            {
                defaultValue = _TryToUInt64(named.Value.Value);
            }
            else if (named.Key == "AllowedValues" && named.Value.Value is string av)
            {
                allowedValues = av;
            }
            else if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
        }

        // Validate and pre-format enum pairs at extraction time so that emission is trivial
        // and any NIGEN005 diagnostics point back to the attribute (not to generated code).
        string formattedPairs = _FormatEnumPairs(allowedValues, name, className, diagnostics);
        string defaultStr = defaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture);

        return new SettingInfo(fieldSymbol.Name, name, uiName, groupName, "Enum", defaultStr, desc,
            EnumValues: formattedPairs);
    }

    /// <summary>Extracts a <c>[BoolArraySetting]</c> descriptor with an emit-ready default expression.</summary>
    private static SettingInfo? _ExtractBoolArraySettingInfo(
        IFieldSymbol fieldSymbol, AttributeData attr, string className, List<DiagnosticInfo> diagnostics)
    {
        if (!_TryExtractSettingHeader(fieldSymbol, attr, "BoolArraySettingAttribute", className, diagnostics,
            out string name, out string uiName, out string groupName))
        {
            return null;
        }

        string defaultExpr = "global::System.Array.Empty<bool>()";
        string? desc = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "Default")
            {
                defaultExpr = _FormatBoolArrayLiteral(named.Value);
            }
            else if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
        }

        return new SettingInfo(fieldSymbol.Name, name, uiName, groupName, "BoolArray", defaultExpr, desc);
    }

    /// <summary>Extracts a <c>[StringArraySetting]</c> descriptor. Null default elements emit NIGEN014.</summary>
    private static SettingInfo? _ExtractStringArraySettingInfo(
        IFieldSymbol fieldSymbol, AttributeData attr, string className, List<DiagnosticInfo> diagnostics)
    {
        if (!_TryExtractSettingHeader(fieldSymbol, attr, "StringArraySettingAttribute", className, diagnostics,
            out string name, out string uiName, out string groupName))
        {
            return null;
        }

        string defaultExpr = "global::System.Array.Empty<string>()";
        string? desc = null;
        string? placeholder = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "Default")
            {
                string? formatted = _TryFormatStringArrayLiteral(
                    named.Value, "StringArraySettingAttribute", fieldSymbol.Name, className, diagnostics);
                if (formatted is null)
                {
                    return null;
                }

                defaultExpr = formatted;
            }
            else if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
            else if (named.Key == "Placeholder")
            {
                placeholder = named.Value.Value as string;
            }
        }

        placeholder = _ValidatePlaceholder(placeholder, name, className, diagnostics);
        return new SettingInfo(fieldSymbol.Name, name, uiName, groupName, "StringArray", defaultExpr, desc,
            Placeholder: placeholder);
    }

    /// <summary>Extracts a <c>[F64ArraySetting]</c> descriptor with optional NaN-unset min/max.</summary>
    private static SettingInfo? _ExtractF64ArraySettingInfo(
        IFieldSymbol fieldSymbol, AttributeData attr, string className, List<DiagnosticInfo> diagnostics)
    {
        if (!_TryExtractSettingHeader(fieldSymbol, attr, "F64ArraySettingAttribute", className, diagnostics,
            out string name, out string uiName, out string groupName))
        {
            return null;
        }

        string defaultExpr = "global::System.Array.Empty<double>()";
        double min = double.NaN;
        double max = double.NaN;
        string? desc = null;
        string? placeholder = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "Default")
            {
                defaultExpr = _FormatF64ArrayLiteral(named.Value);
            }
            else if (named.Key == "Min" && named.Value.Value is double dMin)
            {
                min = dMin;
            }
            else if (named.Key == "Max" && named.Value.Value is double dMax)
            {
                max = dMax;
            }
            else if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
            else if (named.Key == "Placeholder")
            {
                placeholder = named.Value.Value as string;
            }
        }

        placeholder = _ValidatePlaceholder(placeholder, name, className, diagnostics);
        string? minStr = double.IsNaN(min) ? null : min.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        string? maxStr = double.IsNaN(max) ? null : max.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        return new SettingInfo(fieldSymbol.Name, name, uiName, groupName, "F64Array", defaultExpr, desc, minStr, maxStr,
            Placeholder: placeholder);
    }

    /// <summary>Extracts a <c>[U64ArraySetting]</c> descriptor with HasMin/HasMax like scalar U64.</summary>
    private static SettingInfo? _ExtractU64ArraySettingInfo(
        IFieldSymbol fieldSymbol, AttributeData attr, string className, List<DiagnosticInfo> diagnostics)
    {
        if (!_TryExtractSettingHeader(fieldSymbol, attr, "U64ArraySettingAttribute", className, diagnostics,
            out string name, out string uiName, out string groupName))
        {
            return null;
        }

        string defaultExpr = "global::System.Array.Empty<ulong>()";
        bool hasMin = false;
        ulong min = 0;
        bool hasMax = false;
        ulong max = 0;
        string? desc = null;
        string? placeholder = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "Default")
            {
                defaultExpr = _FormatU64ArrayLiteral(named.Value);
            }
            else if (named.Key == "HasMin" && named.Value.Value is bool bMin)
            {
                hasMin = bMin;
            }
            else if (named.Key == "HasMax" && named.Value.Value is bool bMax)
            {
                hasMax = bMax;
            }
            else if (named.Key == "Min")
            {
                min = _TryToUInt64(named.Value.Value);
            }
            else if (named.Key == "Max")
            {
                max = _TryToUInt64(named.Value.Value);
            }
            else if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
            else if (named.Key == "Placeholder")
            {
                placeholder = named.Value.Value as string;
            }
        }

        placeholder = _ValidatePlaceholder(placeholder, name, className, diagnostics);
        string? minStr = hasMin ? min.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        string? maxStr = hasMax ? max.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        return new SettingInfo(fieldSymbol.Name, name, uiName, groupName, "U64Array", defaultExpr, desc, minStr, maxStr,
            Placeholder: placeholder);
    }

    /// <summary>Extracts a <c>[I64ArraySetting]</c> descriptor with HasMin/HasMax like scalar I64.</summary>
    private static SettingInfo? _ExtractI64ArraySettingInfo(
        IFieldSymbol fieldSymbol, AttributeData attr, string className, List<DiagnosticInfo> diagnostics)
    {
        if (!_TryExtractSettingHeader(fieldSymbol, attr, "I64ArraySettingAttribute", className, diagnostics,
            out string name, out string uiName, out string groupName))
        {
            return null;
        }

        string defaultExpr = "global::System.Array.Empty<long>()";
        bool hasMin = false;
        long min = 0;
        bool hasMax = false;
        long max = 0;
        string? desc = null;
        string? placeholder = null;
        foreach (KeyValuePair<string, TypedConstant> named in attr.NamedArguments)
        {
            if (named.Key == "Default")
            {
                defaultExpr = _FormatI64ArrayLiteral(named.Value);
            }
            else if (named.Key == "HasMin" && named.Value.Value is bool bMin)
            {
                hasMin = bMin;
            }
            else if (named.Key == "HasMax" && named.Value.Value is bool bMax)
            {
                hasMax = bMax;
            }
            else if (named.Key == "Min")
            {
                min = _TryToInt64(named.Value.Value);
            }
            else if (named.Key == "Max")
            {
                max = _TryToInt64(named.Value.Value);
            }
            else if (named.Key == "Description")
            {
                desc = named.Value.Value as string;
            }
            else if (named.Key == "Placeholder")
            {
                placeholder = named.Value.Value as string;
            }
        }

        placeholder = _ValidatePlaceholder(placeholder, name, className, diagnostics);
        string? minStr = hasMin ? min.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        string? maxStr = hasMax ? max.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        return new SettingInfo(fieldSymbol.Name, name, uiName, groupName, "I64Array", defaultExpr, desc, minStr, maxStr,
            Placeholder: placeholder);
    }

    private static string _FormatBoolArrayLiteral(TypedConstant arrayArg)
    {
        if (arrayArg.Kind != TypedConstantKind.Array || arrayArg.Values.Length == 0)
        {
            return "global::System.Array.Empty<bool>()";
        }

        System.Text.StringBuilder sb = new();
        sb.Append("new bool[] { ");
        for (int i = 0; i < arrayArg.Values.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(", ");
            }

            bool element = arrayArg.Values[i].Value is bool b && b;
            sb.Append(element ? "true" : "false");
        }

        sb.Append(" }");
        return sb.ToString();
    }

    private static string? _TryFormatStringArrayLiteral(
        TypedConstant arrayArg, string attributeName, string fieldName, string className,
        List<DiagnosticInfo> diagnostics)
    {
        if (arrayArg.Kind != TypedConstantKind.Array || arrayArg.Values.Length == 0)
        {
            return "global::System.Array.Empty<string>()";
        }

        System.Text.StringBuilder sb = new();
        sb.Append("new string[] { ");
        for (int i = 0; i < arrayArg.Values.Length; i++)
        {
            if (arrayArg.Values[i].Value is not string s)
            {
                diagnostics.Add(new DiagnosticInfo(
                    _DiagNullArraySettingDefaultElement, attributeName, fieldName, className));
                return null;
            }

            if (i > 0)
            {
                sb.Append(", ");
            }

            sb.Append('"');
            sb.Append(_EscapeString(s));
            sb.Append('"');
        }

        sb.Append(" }");
        return sb.ToString();
    }

    /// <summary>Validates and formats <c>Filters</c> on <c>[PathSetting]</c> / <c>[PathArraySetting]</c>.</summary>
    private static string? _TryFormatAndValidatePathFilters(
        TypedConstant arrayArg, string pathKind, string attributeName, string fieldName, string className,
        List<DiagnosticInfo> diagnostics)
    {
        string? formatted = _TryFormatStringArrayLiteral(arrayArg, attributeName, fieldName, className, diagnostics);
        if (formatted is null)
        {
            return null;
        }

        if (arrayArg.Kind == TypedConstantKind.Array && arrayArg.Values.Length > 0)
        {
            if (pathKind == "Folder")
            {
                diagnostics.Add(new DiagnosticInfo(
                    _DiagInvalidPathSettingFilters, attributeName, fieldName, className,
                    "Filters are not allowed when Kind is Folder."));
                return null;
            }

            for (int i = 0; i < arrayArg.Values.Length; i++)
            {
                string filter = (string)arrayArg.Values[i].Value!;
                if (!_IsValidPathFilter(filter))
                {
                    diagnostics.Add(new DiagnosticInfo(
                        _DiagInvalidPathSettingFilters, attributeName, fieldName, className,
                        Invariant($"Filter '{filter}' must have the form '*.ext' with valid extension characters.")));
                    return null;
                }
            }
        }

        return formatted;
    }

    /// <summary>Checks whether a path filter matches <c>*.ext</c> without path separators, wildcards, whitespace, or
    /// control characters.</summary>
    private static bool _IsValidPathFilter(string filter)
    {
        if (filter.Length < 3 || filter[0] != '*' || filter[1] != '.')
        {
            return false;
        }

        for (int i = 2; i < filter.Length; i++)
        {
            char c = filter[i];
            if (char.IsControl(c) || char.IsWhiteSpace(c) || c == '*' || c == '?' || c == '/' || c == '\\'
                || c == ':' || c == ';')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Validates an optional setting placeholder, emitting NIGEN018 when blank or containing control
    /// characters or line/paragraph separators.</summary>
    private static string? _ValidatePlaceholder(
        string? placeholder, string settingName, string className, List<DiagnosticInfo> diagnostics)
    {
        if (placeholder is null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(placeholder))
        {
            diagnostics.Add(new DiagnosticInfo(_DiagInvalidSettingPlaceholder, settingName, className));
            return null;
        }

        foreach (char c in placeholder)
        {
            if (char.IsControl(c) || c == '\u2028' || c == '\u2029')
            {
                diagnostics.Add(new DiagnosticInfo(_DiagInvalidSettingPlaceholder, settingName, className));
                return null;
            }
        }

        return placeholder;
    }

    private static string _FormatF64ArrayLiteral(TypedConstant arrayArg)
    {
        if (arrayArg.Kind != TypedConstantKind.Array || arrayArg.Values.Length == 0)
        {
            return "global::System.Array.Empty<double>()";
        }

        System.Text.StringBuilder sb = new();
        sb.Append("new double[] { ");
        for (int i = 0; i < arrayArg.Values.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(", ");
            }

            double d = arrayArg.Values[i].Value is double parsed ? parsed : 0.0;
            sb.Append(d.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        }

        sb.Append(" }");
        return sb.ToString();
    }

    private static string _FormatU64ArrayLiteral(TypedConstant arrayArg)
    {
        if (arrayArg.Kind != TypedConstantKind.Array || arrayArg.Values.Length == 0)
        {
            return "global::System.Array.Empty<ulong>()";
        }

        System.Text.StringBuilder sb = new();
        sb.Append("new ulong[] { ");
        for (int i = 0; i < arrayArg.Values.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(", ");
            }

            ulong u = _TryToUInt64(arrayArg.Values[i].Value);
            sb.Append(u.ToString(System.Globalization.CultureInfo.InvariantCulture));
            sb.Append("UL");
        }

        sb.Append(" }");
        return sb.ToString();
    }

    private static string _FormatI64ArrayLiteral(TypedConstant arrayArg)
    {
        if (arrayArg.Kind != TypedConstantKind.Array || arrayArg.Values.Length == 0)
        {
            return "global::System.Array.Empty<long>()";
        }

        System.Text.StringBuilder sb = new();
        sb.Append("new long[] { ");
        for (int i = 0; i < arrayArg.Values.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(", ");
            }

            long l = _TryToInt64(arrayArg.Values[i].Value);
            sb.Append(l.ToString(System.Globalization.CultureInfo.InvariantCulture));
            sb.Append('L');
        }

        sb.Append(" }");
        return sb.ToString();
    }

    #endregion

    #region Validation

    /// <summary>Checks for duplicate field, setting, and table names within one protocol class and appends
    /// diagnostics.</summary>
    private static void _ValidateDuplicates(
        string className,
        List<FieldInfo> fields,
        List<SettingInfo> settings,
        List<ProtocolTableInfo> tables,
        List<DiagnosticInfo> diagnostics)
    {
        HashSet<string> fieldNames = [];
        foreach (FieldInfo f in fields)
        {
            if (!fieldNames.Add(f.Name))
            {
                diagnostics.Add(new DiagnosticInfo(_DiagDuplicateFieldName, className, f.Name));
            }
        }

        HashSet<string> settingNames = [];
        foreach (SettingInfo s in settings)
        {
            if (!settingNames.Add(s.Name))
            {
                diagnostics.Add(new DiagnosticInfo(_DiagDuplicateSettingName, className, s.Name));
            }
        }

        HashSet<string> tableNames = [];
        foreach (ProtocolTableInfo t in tables)
        {
            if (!tableNames.Add(t.Name))
            {
                diagnostics.Add(new DiagnosticInfo(_DiagDuplicateTableName, className, t.Name));
            }
        }
    }

    #endregion

    #region Extraction Utilities

    /// <summary>
    /// Safely converts a boxed attribute constructor value (which may be <see langword="null"/> or
    /// any integral type) to <see cref="ulong"/>. Returns 0 when the value cannot be converted.
    /// </summary>
    /// <remarks>
    /// The <c>_ =&gt; 0UL</c> fallback is intentionally silent: attribute arguments are validated
    /// by the C# compiler against the declared parameter type before they reach the generator, so an
    /// unexpected runtime type here indicates a malformed or partially-bound symbol (e.g. during
    /// incremental edits). Emitting 0 keeps generation deterministic and avoids throwing inside the
    /// generator pipeline; the resulting code is still re-generated correctly once the symbol binds.
    /// Signed values are reinterpreted via an unchecked cast (two's-complement bit pattern preserved),
    /// never range-clamped, so callers must treat the result as a raw bit pattern, not a magnitude.
    /// </remarks>
    private static ulong _TryToUInt64(object? value) => value switch
    {
        null => 0UL,
        byte b => b,
        sbyte s => (ulong)s,
        short s => (ulong)s,
        ushort u => u,
        int i => (ulong)i,
        uint u => u,
        long l => (ulong)l,
        ulong u => u,
        true => 1UL,
        false => 0UL,
        _ => 0UL
    };

    /// <summary>Safely converts a boxed attribute constructor value to <see cref="long"/>.
    /// Returns 0 for null or non-numeric types.</summary>
    /// <remarks>
    /// As with <see cref="_TryToUInt64"/>, the <c>_ =&gt; 0L</c> fallback is deliberately silent because
    /// attribute arguments are compiler-validated before reaching the generator; a non-numeric value here
    /// signals an unbound/malformed symbol during incremental compilation. Returning 0 keeps the pipeline
    /// non-throwing and deterministic. The <c>ulong</c> case reinterprets the bit pattern via an unchecked
    /// cast rather than clamping, so large unsigned values surface as negative <see cref="long"/> values.
    /// </remarks>
    private static long _TryToInt64(object? value) => value switch
    {
        null => 0L,
        byte b => b,
        sbyte s => s,
        short s => s,
        ushort u => u,
        int i => i,
        uint u => u,
        long l => l,
        ulong u => (long)u,
        true => 1L,
        false => 0L,
        _ => 0L
    };

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="name"/> consists only of
    /// letters, digits, dots, and underscores ([a-zA-Z0-9._]).
    /// </summary>
    private static bool _IsValidGroupOrTableName(string name)
    {
        if (name.Length == 0)
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!char.IsLetterOrDigit(c) && c != '.' && c != '_')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Returns <see langword="true"/> when at least one of the user-authored declarations of
    /// <paramref name="classSymbol"/> carries the <c>partial</c> modifier. Required because the
    /// generator emits <c>partial class</c> contributions; a missing modifier would produce
    /// CS0260 from the generated source rather than a meaningful diagnostic on the user's class.
    /// </summary>
    private static bool _IsDeclaredPartial(INamedTypeSymbol classSymbol)
    {
        foreach (SyntaxReference syntaxRef in classSymbol.DeclaringSyntaxReferences)
        {
            if (syntaxRef.GetSyntax() is Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax classDecl
                && classDecl.Modifiers.Any(m => m.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.PartialKeyword)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Sets <paramref name="isKnown"/> to <see langword="false"/> and returns
    /// <paramref name="fallback"/>. Used in switch expressions to record an
    /// unknown branch while still returning a valid fallback value.
    /// </summary>
    private static string _SetUnknown(out bool isKnown, string fallback)
    {
        isKnown = false;
        return fallback;
    }

    /// <summary>Converts a byte array to an uppercase hex string (e.g. <c>[0x01, 0xAB]</c> -> <c>"01AB"</c>).</summary>
    private static string _BytesToHex(byte[] bytes)
    {
        StringBuilder sbHex = new(bytes.Length * 2);
        foreach (byte b in bytes)
        {
            sbHex.AppendFormat(CultureInfo.InvariantCulture, "{0:X2}", b);
        }

        return sbHex.ToString();
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="hex"/> is a non-empty, even-length
    /// string whose characters are exclusively hex digits (0-9, a-f, A-F).
    /// </summary>
    private static bool _IsValidHex(string hex)
    {
        if (hex.Length == 0 || hex.Length % 2 != 0)
        {
            return false;
        }

        foreach (char c in hex)
        {
            // Accept both uppercase and lowercase hex digits to handle user-supplied values.
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Parses and validates a semicolon-delimited "Name=Value" string, emitting NIGEN005
    /// diagnostics for any entry whose value cannot be parsed as a <see cref="ulong"/>.
    /// Returns the C# tuple initializer string for the generated EnumSettingMetadata.FromPairs call.
    /// </summary>
    private static string _FormatEnumPairs(string allowedValues, string settingName, string className,
        List<DiagnosticInfo> diagnostics)
    {
        if (string.IsNullOrWhiteSpace(allowedValues))
        {
            return "";
        }

        StringBuilder sb = new();
        string[] pairs = allowedValues.Split(';');
        foreach (string rawPair in pairs)
        {
            string pair = rawPair.Trim();
            if (pair.Length == 0)
            {
                continue;
            }

            int eqIndex = pair.IndexOf('=');
            if (eqIndex < 0)
            {
                continue;
            }

            string entryName = pair.Substring(0, eqIndex).Trim();
            string entryValue = pair.Substring(eqIndex + 1).Trim();

            if (!ulong.TryParse(entryValue, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo
                .InvariantCulture, out _))
            {
                diagnostics.Add(new DiagnosticInfo(_DiagInvalidEnumPairValue, entryName, entryValue, settingName + " in "
                    + className));
                continue;
            }

            if (sb.Length > 0)
            {
                sb.Append(", ");
            }

            sb.Append(Invariant($"(\"{_EscapeString(entryName)}\", {entryValue})"));
        }

        return sb.ToString();
    }

    #endregion
}

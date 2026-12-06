// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// Decodes the argument types of custom attribute blobs as type names, so the scan can read the string arguments of
/// <c>[PluginEntry]</c>, <c>[PluginRequiresHost]</c>, and the informational version without loading the assembly.
/// Stateless;
/// thread-safe; one shared instance.
/// </summary>
internal sealed class AttributeArgumentTypes : ICustomAttributeTypeProvider<string>
{
    /// <summary>The shared instance.</summary>
    internal static AttributeArgumentTypes Instance { get; } = new();

    /// <summary>Creates the provider; use <see cref="Instance"/>.</summary>
    private AttributeArgumentTypes()
    {
    }

    /// <summary>The name of a primitive type, for example <c>String</c>.</summary>
    /// <param name="typeCode">The primitive type code.</param>
    /// <returns>The code's name.</returns>
    public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();

    /// <summary>The name of <see cref="Type"/> arguments.</summary>
    /// <returns><c>System.Type</c>.</returns>
    public string GetSystemType() => "System.Type";

    /// <summary>The name of a one-dimensional array of an element type.</summary>
    /// <param name="elementType">The element type name.</param>
    /// <returns>The element name with <c>[]</c>.</returns>
    public string GetSZArrayType(string elementType) => elementType + "[]";

    /// <summary>The name of a type defined in the module.</summary>
    /// <param name="reader">The metadata.</param>
    /// <param name="handle">The definition.</param>
    /// <param name="rawTypeKind">Unused: the name does not depend on it.</param>
    /// <returns>The type's name.</returns>
    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) =>
        reader.GetString(reader.GetTypeDefinition(handle).Name);

    /// <summary>The name of a referenced type.</summary>
    /// <param name="reader">The metadata.</param>
    /// <param name="handle">The reference.</param>
    /// <param name="rawTypeKind">Unused: the name does not depend on it.</param>
    /// <returns>The type's name.</returns>
    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) =>
        reader.GetString(reader.GetTypeReference(handle).Name);

    /// <summary>A type named in serialized form.</summary>
    /// <param name="name">The serialized name.</param>
    /// <returns>The name.</returns>
    public string GetTypeFromSerializedName(string name) => name;

    /// <summary>Enum arguments are not read: neither attribute the scan reads has one.</summary>
    /// <param name="type">The enum type name.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="BadImageFormatException">Always: the scan reports the attribute as unreadable.</exception>
    public PrimitiveTypeCode GetUnderlyingEnumType(string type) => throw new BadImageFormatException("Enum arguments are not read.");

    /// <summary>Whether a type name is <see cref="Type"/>.</summary>
    /// <param name="type">The type name.</param>
    /// <returns><see langword="true"/> for <c>System.Type</c>.</returns>
    public bool IsSystemType(string type) => type == "System.Type";
}

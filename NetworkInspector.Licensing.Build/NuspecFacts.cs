// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Build;

/// <summary>The license facts of a package's nuspec; each <see langword="null"/> when the nuspec does not state
/// it.</summary>
/// <param name="LicenseExpression">The <c>license</c> element with <c>type="expression"</c>.</param>
/// <param name="LicenseFile">The <c>license</c> element with <c>type="file"</c>: a path inside the package.</param>
/// <param name="Copyright">The <c>copyright</c> element.</param>
/// <param name="Authors">The <c>authors</c> element.</param>
/// <param name="ProjectUrl">The <c>projectUrl</c> element.</param>
/// <param name="LicenseUrl">The <c>licenseUrl</c> element.</param>
internal sealed record NuspecFacts(string? LicenseExpression, string? LicenseFile, string? Copyright, string? Authors,
    string? ProjectUrl,
    string? LicenseUrl)
{
    /// <summary>The largest nuspec read, in characters (16 Mi). A FACT of sanity: a nuspec is a few
    /// kilobytes.</summary>
    private const long _MaxCharacters = 16L * 1024 * 1024;

    /// <summary>Reads the facts of a nuspec file.</summary>
    /// <param name="nuspecPath">The file.</param>
    /// <param name="facts">The facts when the method returns <see langword="true"/>.</param>
    /// <param name="problem"><c>{file}: {reader message}</c> when it returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> for a readable nuspec.</returns>
    /// <remarks>
    /// Security: a nuspec comes from a downloaded package. DTDs are prohibited and no resolver is set, so an entity
    /// cannot
    /// expand or reach a file or the network; the document size is bounded. Elements are matched by local name, so
    /// every nuspec
    /// namespace version (2010/07 to 2013/05) reads alike. Rejected: XmlDocument (loads the whole tree; the same
    /// settings would
    /// be needed anyway).
    /// </remarks>
    internal static bool TryRead(string nuspecPath, [NotNullWhen(true)] out NuspecFacts? facts, [NotNullWhen(
        false)] out string? problem)
    {
        XmlReaderSettings settings = new()
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = _MaxCharacters,
            IgnoreComments = true,
        };

        string? expression = null;
        string? file = null;
        string? copyright = null;
        string? authors = null;
        string? projectUrl = null;
        string? licenseUrl = null;
        try
        {
            using XmlReader reader = XmlReader.Create(nuspecPath, settings);

            // Only read direct children of <package>/<metadata> (depth 2) so nested elements with colliding local
            // names (such as inside <dependencies>) cannot overwrite package metadata.
            bool inPackage = false;
            bool inMetadata = false;
            _ = reader.Read();
            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (reader.Depth == 0)
                    {
                        inPackage = reader.LocalName == "package" && !reader.IsEmptyElement;
                        inMetadata = false;
                        _ = reader.Read();
                        continue;
                    }

                    if (reader.Depth == 1 && inPackage)
                    {
                        inMetadata = reader.LocalName == "metadata" && !reader.IsEmptyElement;
                        _ = reader.Read();
                        continue;
                    }

                    if (reader.Depth == 2 && inPackage && inMetadata && _IsFact(reader.LocalName))
                    {
                        // ReadElementContentAsString advances past the element's end tag, so do not call Read again.
                        string name = reader.LocalName;
                        string? type = reader.GetAttribute("type");
                        string value = reader.ReadElementContentAsString().Trim();
                        switch (name)
                        {
                            case "license" when type == "expression":
                                expression = value;
                                break;
                            case "license" when type == "file":
                                file = value;
                                break;
                            case "copyright":
                                copyright = value;
                                break;
                            case "authors":
                                authors = value;
                                break;
                            case "projectUrl":
                                projectUrl = value;
                                break;
                            case "licenseUrl":
                                licenseUrl = value;
                                break;
                            default:
                                break;
                        }

                        continue;
                    }
                }
                else if (reader.NodeType == XmlNodeType.EndElement)
                {
                    if (reader.Depth == 1 && reader.LocalName == "metadata")
                    {
                        inMetadata = false;
                    }
                    else if (reader.Depth == 0 && reader.LocalName == "package")
                    {
                        inPackage = false;
                        inMetadata = false;
                    }
                }

                _ = reader.Read();
            }
        }
        catch (XmlException exception)
        {
            facts = null;
            problem = string.Concat(nuspecPath, ": ", exception.Message);
            return false;
        }

        facts = new NuspecFacts(_Stated(expression), _Stated(file), _Stated(copyright), _Stated(authors), _Stated(
            projectUrl), _Stated(licenseUrl));
        problem = null;
        return true;
    }

    /// <summary>Whether an element holds one of the read facts.</summary>
    /// <param name="localName">The element's local name.</param>
    /// <returns><see langword="true"/> for license, copyright, authors, projectUrl, licenseUrl.</returns>
    private static bool _IsFact(string localName) => localName is "license" or "copyright" or "authors" or "projectUrl" or "licenseUrl";

    /// <summary>A value, or <see langword="null"/> when it is empty.</summary>
    /// <param name="value">The trimmed value.</param>
    /// <returns>The value or <see langword="null"/>.</returns>
    private static string? _Stated(string? value) => string.IsNullOrEmpty(value)
        ? null
        : value;
}

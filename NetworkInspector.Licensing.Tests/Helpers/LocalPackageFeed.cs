// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests.Helpers;

/// <summary>Writes minimal NuGet packages into a folder feed for the fixture builds. Stateless; thread-safe.</summary>
internal static class LocalPackageFeed
{
    /// <summary>
    /// Writes <c>{id}.{version}.nupkg</c>: a nuspec with the given metadata and one content file copied to the output,
    /// so the
    /// package ships (its assets hold a <c>contentFiles</c> entry).
    /// </summary>
    /// <param name="folder">The feed folder.</param>
    /// <param name="id">The package id.</param>
    /// <param name="version">The version.</param>
    /// <param name="metadataXml">Extra elements inside <c>metadata</c>, for example the license and copyright.</param>
    internal static void Write(string folder, string id, string version, string metadataXml)
    {
        _ = Directory.CreateDirectory(folder);
        string path = Path.Join(folder, string.Concat(id, ".", version, ".nupkg"));
        using FileStream stream = new(path, FileMode.Create, FileAccess.Write);
        using System.IO.Compression.ZipArchive archive = new(stream, System.IO.Compression.ZipArchiveMode.Create);

        _WriteEntry(archive, "[Content_Types].xml",
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
            + "<Default Extension=\"nuspec\" ContentType=\"application/octet\" /><Default Extension=\"txt\" ContentType=\"application/octet\" />"
            + "<Default Extension=\"dll\" ContentType=\"application/octet-stream\" /></Types>");
        _WriteEntry(archive, string.Concat(id, ".nuspec"),
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><package xmlns=\"http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd\"><metadata>"
            + "<id>" + id + "</id><version>" + version + "</version><description>Test package.</description>" + metadataXml
            + "<contentFiles><files include=\"any/any/*.txt\" buildAction=\"None\" copyToOutput=\"true\" /></contentFiles>"
            + "</metadata></package>");
        if (id == "Ni.Test.Private")
        {
            // A real managed runtime asset. The fixture compares the private package entry with its copied DLL.
            using FileStream source = File.OpenRead(typeof(LicenseInventory).Assembly.Location);
            using Stream target = archive.CreateEntry("lib/net10.0/NetworkInspector.Licensing.dll").Open();
            source.CopyTo(target);
        }

        _WriteEntry(archive, string.Concat("contentFiles/any/any/", id, ".txt"), "Content of " + id + ".");
    }

    /// <summary>Writes one UTF-8 entry.</summary>
    /// <param name="archive">The archive.</param>
    /// <param name="name">The entry name.</param>
    /// <param name="content">The text.</param>
    private static void _WriteEntry(System.IO.Compression.ZipArchive archive, string name, string content)
    {
        System.IO.Compression.ZipArchiveEntry entry = archive.CreateEntry(name);
        using StreamWriter writer = new(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }
}

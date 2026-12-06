// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>Fixed inputs of a <see cref="PluginLoader"/>; validated by its constructor.</summary>
/// <param name="ScanCacheFile">Full path of the scan cache file; the folder is created on the first write. A missing,
/// unreadable, or foreign file is treated as an empty cache.</param>
/// <param name="ApplicationName">The application's UI name, 1–200 characters; appears in skip reasons ("… which Sample
/// Application does not define", "needs Sample Application 2.0.0 or newer, this is 1.4.0").</param>
/// <param name="HostVersion">The application's own semantic version, which plugins state host requirements against; for
/// a
/// base application the identity's version. Any version is valid, <c>0.0.0</c> included.</param>
/// <param name="Kinds">The plugin kinds the application defines; names unique ignoring case; may be empty (then every
/// plugin is skipped).</param>
/// <param name="BuiltInPlugins">Entry types that ship with the application, in load order: public non-abstract classes
/// with
/// a public parameterless constructor and <see cref="PluginEntryAttribute"/>. The loader creates one instance of each
/// per
/// load; they win name conflicts against files.</param>
/// <param name="Limits">Live holders of <c>plugins.metadataSize</c> and <c>plugins.callTimeout</c>.</param>
/// <param name="Texts">Hit sentences with the application's change hint.</param>
public sealed record PluginLoaderOptions(string ScanCacheFile, string ApplicationName, SemanticVersion HostVersion,
    IReadOnlyList<PluginKind> Kinds, IReadOnlyList<Type> BuiltInPlugins, PluginLoaderLimits Limits,
        PluginLimitTexts Texts)
{
    /// <summary>Optional path refusal callback asked with the full path of each configured entry and discovered
    /// <c>.dll</c> before any file-system call. Returning a non-empty reason skips touching the path and records a
    /// failed scan row with that reason; returning <see langword="null"/> allows the path.</summary>
    public Func<string, string?>? PathRefusal { get; init; }

    /// <summary>Internal file-system seam for scanner tests.</summary>
    internal IScanFiles? Files { get; init; }
}

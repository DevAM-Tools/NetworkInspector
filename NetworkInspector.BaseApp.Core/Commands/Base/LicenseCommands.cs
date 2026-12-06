// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>One entry of the license inventory. Every text is marked untrusted: inventory texts come from package
/// metadata and
/// plugin files, and one rule per type forgets no entry kind.</summary>
/// <param name="Kind">Application, component, runtime, asset, or plugin.</param>
/// <param name="Name">The package or plugin name.</param>
/// <param name="Version">Its version.</param>
/// <param name="License">The license identifier or name.</param>
/// <param name="Holder">The copyright holder.</param>
/// <param name="Link">The project or license page, or null.</param>
/// <param name="RequiredBy">The direct reference that brought it in, or null.</param>
public sealed record LicenseItem(LicenseEntryKind Kind, [property: UntrustedText] string Name,
    [property: UntrustedText] string Version,
    [property: UntrustedText] string License, [property: UntrustedText] string Holder,
        [property: UntrustedText] string? Link,
    [property: UntrustedText] string? RequiredBy);

/// <summary>The answer of <c>license.read</c>.</summary>
/// <param name="Hash">The hash to accept: 64 lower-case hexadecimal characters.</param>
/// <param name="HashShort">The short form for people.</param>
/// <param name="State">The gate state.</param>
/// <param name="BrokenReason">Why nothing can be accepted, or null.</param>
/// <param name="Entries">One page of the inventory entries without their full texts (read them with
/// <c>license.text</c>).</param>
/// <param name="Cursor">Pass it back to read the next page of entries; <see langword="null"/> on the last page.</param>
/// <param name="Cut">Why the page ended early, or <see langword="null"/>.</param>
public sealed record LicenseReadResult(string Hash, string HashShort, LicenseGateState State, string? BrokenReason,
    IReadOnlyList<LicenseItem> Entries,
    string? Cursor, string? Cut);

/// <summary>Parameters of <c>license.text</c>.</summary>
/// <param name="Name">The entry name.</param>
/// <param name="Version">The entry version.</param>
public sealed record LicenseTextParameters(string Name, string Version);

/// <summary>The answer of <c>license.text</c>.</summary>
/// <param name="Name">The entry name.</param>
/// <param name="Version">The entry version.</param>
/// <param name="Text">The full license text.</param>
public sealed record LicenseTextResult(string Name, string Version, [property: UntrustedText] string Text);

/// <summary>Parameters of <c>license.accept</c>.</summary>
/// <param name="Hash">The hash read with <c>license.read</c>.</param>
public sealed record LicenseAcceptParameters(string Hash);

/// <summary>The commands of the license gate; all reachable before acceptance.</summary>
public static class LicenseCommands
{
    /// <summary>Longest name or version of <c>license.text</c>.</summary>
    private const int _MaxText = 256;

    /// <summary><c>license.read</c>: the inventory, its hash, and the gate state.</summary>
    public static CommandDefinition<PageParameters, LicenseReadResult> Read { get; } = new("license.read",
        "Reads the license inventory of the application and its plugins, its hash, and whether it is accepted.", CommandKind.Read,
        reachableBeforeAcceptance: true);

    /// <summary><c>license.text</c>: the full text of one entry.</summary>
    public static CommandDefinition<LicenseTextParameters, LicenseTextResult> Text { get; } = new("license.text",
        "Reads the full license text of one inventory entry.", CommandKind.Read, reachableBeforeAcceptance: true,
        validate: static parameters => BaseCommandSet.CheckLength(parameters.Name, _MaxText, "name")
            ?? BaseCommandSet.CheckLength(parameters.Version, _MaxText, "version"));

    /// <summary><c>license.accept</c>: accepts the inventory of an explicit hash.</summary>
    public static CommandDefinition<LicenseAcceptParameters, LicenseAcceptResult> Accept { get; } = new("license.accept",
        "Accepts the licenses whose hash license.read showed; there is no acceptance without the hash.", CommandKind.Change,
        reachableBeforeAcceptance: true, validate: static parameters => LicenseMarker.IsHash(parameters.Hash)
            ? null
            : new CommandError(CommandErrorCode.InvalidParameters, "The hash must be 64 lower-case hexadecimal characters.", "hash"));
}

/// <summary>The handlers of <see cref="LicenseCommands"/>. Thread-safe: the gate is.</summary>
/// <param name="services">What the handlers read.</param>
internal sealed class LicenseCommandHandlers(BaseServices services)
{
    /// <summary>Reads the gate and one page of the inventory.</summary>
    /// <param name="parameters">The page.</param>
    /// <param name="context">The call.</param>
    /// <returns>The gate facts with one page of entries, or the refusal of the page size or the cursor.</returns>
    /// <remarks>The list version is the first 8 bytes of the hash: a different inventory has a different hash, so a
    /// cursor of
    /// the old inventory is refused.</remarks>
    internal ValueTask<CommandResult<LicenseReadResult>> ReadAsync(PageParameters parameters, CommandContext context)
    {
        LicenseGate gate = services.Gate;
        string hash = gate.Hash;
        LicenseItem[] items = [.. gate.Inventory.Entries.Select(static entry => new LicenseItem(entry.Kind, entry.Name,
            entry.Version, entry.License,
            entry.Holder, entry.Link, entry.RequiredBy))];
        if (!services.Paging.TryPage("licenses", _VersionOf(hash), items, parameters.PageSize, parameters.Cursor,
            out ReadPage<LicenseItem>? page,
            out CommandError? error))
        {
            return ValueTask.FromResult(CommandResult.Fail<LicenseReadResult>(error.Value));
        }

        return ValueTask.FromResult(CommandResult.Ok(new LicenseReadResult(hash, LicenseHash.Short(hash), gate.State,
            gate.BrokenReason, page.Entries,
            page.Cursor, page.Cut)));
    }

    /// <summary>The list version of an inventory: the first 16 hexadecimal characters of its hash as a
    /// number.</summary>
    /// <param name="hash">The hash.</param>
    /// <returns>The version; 0 for a hash that is not hexadecimal (a broken inventory has no entries to
    /// page).</returns>
    private static long _VersionOf(string hash) =>
        hash.Length >= 16 && long.TryParse(hash.AsSpan(0, 16), NumberStyles.AllowHexSpecifier, CultureInfo
            .InvariantCulture, out long version)
            ? version
            : 0;

    /// <summary>Reads one full license text.</summary>
    /// <param name="parameters">Name and version.</param>
    /// <param name="context">The call.</param>
    /// <returns>The text, or NotFound naming name and version.</returns>
    internal ValueTask<CommandResult<LicenseTextResult>> TextAsync(LicenseTextParameters parameters,
        CommandContext context)
    {
        LicenseEntry? entry = services.Gate.Inventory.Entries.FirstOrDefault(entry =>
            string.Equals(entry.Name, parameters.Name, StringComparison.Ordinal) && string.Equals(entry.Version,
                parameters.Version, StringComparison.Ordinal));
        return ValueTask.FromResult(entry is null
            ? CommandResult.Fail<LicenseTextResult>(new CommandError(CommandErrorCode.NotFound,
                Invariant($"No license entry {StrictParameters.Clip(parameters.Name)} {StrictParameters.Clip(parameters.Version)}."), "name"))
            : CommandResult.Ok(new LicenseTextResult(entry.Name, entry.Version, entry.Text)));
    }

    /// <summary>Accepts the inventory of the given hash.</summary>
    /// <param name="parameters">The hash.</param>
    /// <param name="context">The call.</param>
    /// <returns>The gate state afterwards.</returns>
    internal ValueTask<CommandResult<LicenseAcceptResult>> AcceptAsync(LicenseAcceptParameters parameters,
        CommandContext context) =>
        services.Gate.AcceptAsync(parameters.Hash, context.Origin);
}

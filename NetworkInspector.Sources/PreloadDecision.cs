// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources;

/// <summary>
/// The in-memory vs. mapped/disk backend decision shared by the PCAPNG, BLF, and ASC file sources, and the declaration
/// of the
/// limit every one of them owns. The decision holds no default: each source kind declares its own
/// <c>{kind}.maxPreloadSize</c> limit with <see cref="DeclareLimit"/> and passes the value of its options.
/// </summary>
/// <remarks>Stateless; thread-safe.</remarks>
internal static class PreloadDecision
{
    #region Constants

    /// <summary>
    /// The default of every <c>maxPreloadSize</c> limit: 256 MiB, one number in every process. It is a memory
    /// trade-off, not a
    /// refusal: a larger file is mapped or read from disk, never rejected. Sized for the reference machine (16 GB): a
    /// few
    /// sources open at once stay far below its memory.
    /// </summary>
    internal const long DefaultMaxPreloadSize = 256L << 20;

    #endregion

    #region Public API


    /// <summary>
    /// Returns true when a file of <paramref name="fileSize"/> bytes is loaded into one array: the budget is set,
    /// the file fits the budget, and it fits a .NET array (<see cref="Array.MaxLength"/>). A larger file uses the
    /// mapped/disk backend even with <c>PreloadBudget = long.MaxValue</c> instead of failing in
    /// <see cref="File.ReadAllBytes(string)"/>.
    /// </summary>
    /// <param name="fileSize">File size in bytes.</param>
    /// <param name="preloadBudget">The <c>PreloadBudget</c> option; null means "never preload".</param>
    /// <remarks>
    /// The <see cref="Array.MaxLength"/> cap is a hard limit of the format of the in-memory path (one <c>byte[]</c>
    /// holds
    /// the file and offsets into it are <c>int</c>), not a tuning value: no budget can lift it. The budget itself is a
    /// caller-chosen memory trade-off (see the options of each source). Callers pass the size of the file they hold
    /// open.
    /// </remarks>
    internal static bool ShouldPreload(long fileSize, long? preloadBudget) =>
        preloadBudget.HasValue && fileSize <= Math.Min(preloadBudget.Value, Array.MaxLength);



    /// <summary>
    /// Declares the <c>maxPreloadSize</c> limit of one source kind, with the range and the texts every kind shares.
    /// </summary>
    /// <param name="group">The settings group of the kind (<c>pcapng</c>, <c>blf</c>, <c>asc</c>).</param>
    /// <param name="formatName">The format as a user names it (<c>PCAPNG and PCAP</c>, <c>BLF</c>, <c>ASC</c>).</param>
    /// <param name="largerFiles">What happens to a larger file, as a sentence part (<c>are memory-mapped</c>).</param>
    /// <returns>The definition: bytes, default 256 MiB, range 0 to <see cref="Array.MaxLength"/>.</returns>
    /// <remarks>
    /// Limit record: threat · each preloaded file takes its size in managed memory, and several files of one run
    /// multiply it;
    /// RESOURCE, configurable by every front end; secure by default with a fixed default instead of one derived from
    /// the
    /// process (a 32-bit process gets the same number; the array cap below keeps it valid there). <c>0</c> is a value
    /// (never preload a non-empty file); <c>off</c> preloads every file that fits one array.
    /// </remarks>
    internal static LimitDefinition DeclareLimit(string group, string formatName, string largerFiles) => new(
        group + ".maxPreloadSize",
        LimitUnits.Bytes,
        DefaultMaxPreloadSize,
        0,
        Array.MaxLength,
        new LimitTexts(
            Title: "Largest preloaded " + formatName + " file",
            Description: "The largest " + formatName + " file that is read into memory as one block; larger files " + largerFiles + ".",
            Reason: "A preloaded file takes its whole size in memory, and every open file of a run takes its own.",
            Benefit: "Small files are read from memory at full speed while large files cannot fill the memory.",
            SmallerValues: "More files use the slower path: 16 MiB reads a 20 MiB file from disk instead of from memory.",
            LargerValues: "More memory per file: 2 GiB reads a 1.5 GiB file into memory and holds it until the source closes.",
            OffEffect: "Every file that fits one block of about 2 GiB is read into memory, and several large files can fill it."));

    /// <summary>
    /// Returns true when a file of <paramref name="fileSize"/> bytes is loaded into one array: the file fits the limit
    /// and it
    /// fits a .NET array (<see cref="Array.MaxLength"/>). A larger file uses the mapped/disk backend even with
    /// <see cref="LimitValue.Off"/> instead of failing in <see cref="File.ReadAllBytes(string)"/>.
    /// </summary>
    /// <param name="fileSize">File size in bytes.</param>
    /// <param name="maxPreloadSize">The <c>MaxPreloadSize</c> option of the source.</param>
    /// <returns><see langword="true"/> when the file is read into memory.</returns>
    /// <remarks>
    /// The <see cref="Array.MaxLength"/> cap is a hard limit of the format of the in-memory path (one <c>byte[]</c>
    /// holds
    /// the file and offsets into it are <c>int</c>), not a tuning value: no limit value can lift it. Not reaching the
    /// preload is
    /// no limit hit: nothing is refused, so nothing is reported. Callers pass the size of the file they hold open.
    /// </remarks>
    internal static bool ShouldPreload(long fileSize, LimitValue maxPreloadSize) =>
        fileSize <= Math.Min(maxPreloadSize.Ceiling, Array.MaxLength);

    #endregion
}

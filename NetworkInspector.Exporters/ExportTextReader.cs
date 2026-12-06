// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters;

/// <summary>
/// Reads the deferred texts of a packet for the exporters and turns a fault of a text's formatter into an exception, so
/// the
/// packet fails as a whole: the exporter skips it (or refuses the batch) and reports an export error that names the
/// cause,
/// instead of writing the stand-in text that Core shows for a failed text.
/// <para>
/// <b>Why:</b> Core contains a formatter fault where a text is read: <c>LazyString.AsString</c>, <c>Field.ToString</c>,
/// and the
/// info text return <see cref="LazyString.FormatFailedText"/>, so a UI list or a debugger display never crashes. An
/// export has a
/// different duty: a file must not silently hold that stand-in as if it were the packet's text. The Try members of Core
/// (<see cref="LazyString.TryGetString(out string, out LazyStringError)"/>,
/// <see cref="FieldValueData.TryGetAsString(out string, out LazyStringError)"/>, <see cref="Packet.TryGetInfo"/>)
/// report the fault,
/// and every exporter read of a text that a dissector built lazily goes through this class.
/// </para>
/// <para>
/// <b>Thread safety:</b> Stateless; safe to call from multiple threads.
/// </para>
/// </summary>
internal static class ExportTextReader
{
    #region Reads that throw on a fault

    /// <summary>
    /// Reads the string of a <see cref="FieldType.String"/> value: the form of <c>FieldValueData.TryGetAsString</c> for
    /// a writer
    /// whose value switch must not pass over a failed text.
    /// </summary>
    /// <param name="data">The value to read.</param>
    /// <param name="value">The string when the value is a string that was obtained; the empty string when it is not a
    /// string.</param>
    /// <returns><see langword="true"/> when the value is a string; <see langword="false"/> when it has another
    /// type.</returns>
    /// <exception cref="InvalidOperationException">The value is a deferred string whose formatter threw; the message is
    /// its message.</exception>
    /// <remarks>
    /// Perf: kept out of line on purpose. The value switches of the writers (<c>WriteFieldValue</c>, the column bag,
    /// the block
    /// builder) are large hot methods; a <see cref="LazyStringError"/> local in their string case is initialized on
    /// every call of
    /// the method and measurably slowed the JSON tree export by 3 to 4 %. Here the local lives in a small method that
    /// only a
    /// string value calls.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static bool TryReadString(in FieldValueData data, out string value)
    {
        if (data.TryGetAsString(out value, out LazyStringError error))
        {
            return true;
        }

        if (error.Code != LazyStringErrorCode.None)
        {
            throw new InvalidOperationException(error.Message);
        }

        return false;
    }

    /// <summary>Reads a custom text or representation and fails when its formatter threw.</summary>
    /// <param name="text">
    /// The text, passed by reference so that a text evaluated here also replaces the deferred object in the location
    /// the caller
    /// passed (a field's own storage for <c>Field.CustomText</c>).
    /// </param>
    /// <returns>The text; the empty string when the text is absent.</returns>
    /// <exception cref="InvalidOperationException">The formatter of the text threw; the message is its
    /// message.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string Read(in LazyString text)
    {
        // Hot path: every custom text of every exported packet. The throw is out of line so that the inlined body stays
        // small.
        if (!text.TryGetString(out string value, out LazyStringError error))
        {
            _ThrowFailed(in error);
        }

        return value;
    }

    /// <summary>Throws the exception that fails the packet for a text whose formatter threw.</summary>
    /// <param name="error">The fault that the Try member reported.</param>
    /// <exception cref="InvalidOperationException">Always; the message is the formatter's message.</exception>
    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void _ThrowFailed(in LazyStringError error) => throw new InvalidOperationException(error.Message);

    /// <summary>Reads the info text of a packet and fails when its formatter threw.</summary>
    /// <param name="packet">The packet whose info is read.</param>
    /// <returns>The info text; the empty string when the packet has none.</returns>
    /// <exception cref="InvalidOperationException">The formatter of the info text threw; the message is its
    /// message.</exception>
    internal static string ReadInfo(Packet packet)
    {
        if (!packet.TryGetInfo(out string info, out LazyStringError error))
        {
            throw new InvalidOperationException(error.Message);
        }

        return info;
    }

    /// <summary>
    /// Fails when <paramref name="data"/> is a deferred string whose formatter threw. Call it before a formatting
    /// member
    /// (<c>TryFormat</c>, <c>TryGetStringSize</c>, <c>ToString</c>) reads a string value, because those members contain
    /// the fault
    /// as the stand-in text. A value of another type, and a string that is built, pass without cost beyond a type
    /// check.
    /// </summary>
    /// <param name="data">The value about to be formatted.</param>
    /// <exception cref="InvalidOperationException">The value is a deferred string whose formatter threw; the message is
    /// its message.</exception>
    internal static void ThrowIfFailedString(in FieldValueData data)
    {
        if (data.Type == FieldType.String
            && !data.TryGetAsString(out _, out LazyStringError error)
            && error.Code != LazyStringErrorCode.None)
        {
            throw new InvalidOperationException(error.Message);
        }
    }

    #endregion
}

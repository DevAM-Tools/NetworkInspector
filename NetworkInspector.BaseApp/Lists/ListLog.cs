// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>The log lines of the virtual list (event ids 2101 to 2112 of the base range). Each line is written at most
/// once per
/// list, and never with values from the browser or the source: only a call name or an exception type.</summary>
/// <remarks>Stateless; thread-safe.</remarks>
internal static partial class ListLog
{
    /// <summary>The logger category of every list.</summary>
    internal const string Category = "NetworkInspector.BaseApp.Lists";

    /// <summary>A browser call carried a value outside the list's checks; the call was acknowledged and
    /// dropped.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="call">The bridge method name, for example <c>Scroll</c>.</param>
    [LoggerMessage(EventId = 2101, Level = LogLevel.Warning, Message = "A list refused a {Call} call with a value outside its checks.")]
    internal static partial void CallRefused(ILogger logger, string call);

    /// <summary>A row source threw while reading rows; the rows show the reason with Retry.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exceptionType">The exception's type name.</param>
    [LoggerMessage(EventId = 2102, Level = LogLevel.Warning, Message = "A list's row source failed to read rows: {ExceptionType}.")]
    internal static partial void ReadFailed(ILogger logger, string exceptionType);
}

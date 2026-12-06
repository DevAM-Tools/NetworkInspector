// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Dashboard;

/// <summary>The log lines of the dashboard (event ids 2201 to 2209 of the base range); never with values from the
/// browser or a
/// widget's state: only a type id or an exception type.</summary>
/// <remarks>Stateless; thread-safe.</remarks>
internal static partial class DashboardLog
{
    /// <summary>The logger category of the dashboard and its frames.</summary>
    internal const string Category = "NetworkInspector.BaseApp.Dashboard";

    /// <summary>A widget's view failed; its frame shows the failure panel.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="typeId">The widget type.</param>
    /// <param name="exceptionType">The exception's type name.</param>
    [LoggerMessage(EventId = 2201, Level = LogLevel.Warning, Message = "A widget of type {TypeId} failed: {ExceptionType}.")]
    internal static partial void WidgetFailed(ILogger logger, string typeId, string exceptionType);

    /// <summary>The return of a widget whose last detached window closed was refused with an unexpected
    /// error.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="widget">The widget id.</param>
    /// <param name="error">The error code.</param>
    [LoggerMessage(EventId = 2202, Level = LogLevel.Warning, Message = "Widget {Widget} could not return after its window closed: {Error}.")]
    internal static partial void ReturnFailed(ILogger logger, long widget, string error);
}

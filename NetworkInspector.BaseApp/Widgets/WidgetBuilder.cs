// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Widgets;

/// <summary>The application's widgets: widget types with their views, the default dashboard layout, and the id of the
/// one dashboard
/// page.</summary>
/// <remarks>Fill it before <c>Build</c>; a call after <c>Build</c> throws. Not thread-safe (the build thread
/// only).</remarks>
public sealed class WidgetBuilder
{
    /// <summary>The core's widget types.</summary>
    private readonly WidgetRegistry _Registry;

    /// <summary>The web registrations (the catalog, the freeze flag).</summary>
    private readonly WebRegistrations _Web;

    /// <summary>The page id set by the application, or null.</summary>
    private string? _DashboardPageId;

    /// <summary>Creates the builder.</summary>
    /// <param name="registry">The core's widget types.</param>
    /// <param name="web">The web registrations.</param>
    internal WidgetBuilder(WidgetRegistry registry, WebRegistrations web)
    {
        _Registry = registry;
        _Web = web;

        // The one statuses object of the run: the application's by-id set and the route of dashboard.read and
        // widget.setStatus.
        Statuses = new WidgetStatuses(web);
        registry.StatusRoute = Statuses;
    }

    /// <summary>Sets a widget's status line by its id for every window, from any thread, once the run started: keep it
    /// in a service
    /// (it is also injectable). A set before the run starts is refused with a sentence.</summary>
    /// <example><code>
    /// WidgetStatuses statuses = builder.Widgets.Statuses;
    /// statuses.TrySet(widgetId, new WidgetStatus(StatusState.Busy, [new("counting")]), out _);
    /// </code></example>
    public WidgetStatuses Statuses { get; }

    /// <summary>Whether dashboard layout persistence is enabled (the default); <see langword="false"/> after
    /// <see cref="DisableLayoutPersistence"/>.</summary>
    public bool IsLayoutPersistenceEnabled => _Registry.IsLayoutPersistenceEnabled;

    /// <summary>Disables dashboard layout persistence for this application run: the dashboard starts from
    /// <see cref="DefaultLayout"/>, neither reads nor writes <c>"dashboard"</c> in <c>ui-state.json</c>, and omits the
    /// dashboard layout menu, layout transfer/reset commands, and <c>ui.layoutImportSize</c>. Idempotent before
    /// <c>Build</c>.</summary>
    /// <exception cref="InvalidOperationException"><c>Build</c> ran.</exception>
    public void DisableLayoutPersistence()
    {
        _ThrowIfFrozen();
        _Registry.DisableLayoutPersistence();
    }

    /// <summary>The application's default dashboard: what a fresh settings folder and <c>dashboard.reset</c> show.
    /// Every column
    /// must name a registered type (checked when the core is composed).</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public DashboardLayout DefaultLayout
    {
        get => _Registry.DefaultLayout;
        set
        {
            _ThrowIfFrozen();
            _Registry.DefaultLayout = value;
        }
    }

    /// <summary>The id of the application's dashboard page; null (the default) offers no dashboard. One per
    /// application.</summary>
    /// <exception cref="ArgumentException">The id breaks the page id rule (lower case words joined by <c>-</c> or
    /// <c>.</c>).</exception>
    public string? DashboardPageId
    {
        get => _DashboardPageId;
        set
        {
            _ThrowIfFrozen();
            if (value is not null && !PageRegistry.IsValidPageId(value))
            {
                throw new ArgumentException(Invariant($"The dashboard page id '{WebMessages.Clip(value)}' breaks the page id rule."), nameof(value));
            }

            _DashboardPageId = value;
        }
    }

    /// <summary>Registers a widget type and its view.</summary>
    /// <typeparam name="TComponent">The view.</typeparam>
    /// <typeparam name="TState">The state.</typeparam>
    /// <param name="type">The type: a plain <see cref="WidgetType{TState}"/> or a
    /// <see cref="PersistentWidgetType{TState}"/>, whose
    /// state is stored with the layout.</param>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The type id is registered already, or <c>Build</c> ran.</exception>
    public void Add<TComponent, TState>(WidgetType<TState> type)
        where TComponent : WidgetView<TState>
        where TState : class
    {
        ArgumentNullException.ThrowIfNull(type);
        _ThrowIfFrozen();
        if (!_Registry.TryAdd(type, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        _Web.Widgets.Add([new WidgetRegistration<TComponent, TState>(type)]);
    }

    /// <summary>Throws after <c>Build</c>.</summary>
    private void _ThrowIfFrozen()
    {
        if (_Web.IsFrozen)
        {
            throw new InvalidOperationException("The application builder is frozen: Build() ran.");
        }
    }
}

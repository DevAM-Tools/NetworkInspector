// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp;

/// <summary>The popup types of an application, each with the view that renders it.</summary>
/// <remarks>Not thread-safe: fill it on the thread that runs <c>Main</c>, before
/// <see cref="BaseApplicationBuilder.Build"/>.</remarks>
public sealed class PopupBuilder
{
    /// <summary>The core's popup registry.</summary>
    private readonly PopupRegistry _Registry;

    /// <summary>The web registrations.</summary>
    private readonly WebRegistrations _Web;

    /// <summary>Creates the builder of one application.</summary>
    /// <param name="registry">The core's popup registry.</param>
    /// <param name="web">The web registrations.</param>
    internal PopupBuilder(PopupRegistry registry, WebRegistrations web)
    {
        _Registry = registry;
        _Web = web;
    }

    /// <summary>Adds a popup type and its view.</summary>
    /// <typeparam name="TComponent">The view, a <see cref="PopupView{TParameters, TResult}"/>.</typeparam>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The answer record.</typeparam>
    /// <param name="type">The popup type.</param>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The id is taken, or the builder is frozen.</exception>
    public void Add<TComponent, TParameters, TResult>(PopupType<TParameters, TResult> type)
        where TComponent : PopupView<TParameters, TResult>
        where TParameters : class
        where TResult : class => _Add(type, new PopupViewEntry(typeof(TComponent), null));

    /// <summary>Adds an option form: its popup type with the generic option form view.</summary>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="form">The form type.</param>
    /// <exception cref="ArgumentNullException"><paramref name="form"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The id is taken, or the builder is frozen.</exception>
    public void AddOptionForm<TResult>(OptionFormType<TResult> form)
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(form);
        _Add(form.Popup, new PopupViewEntry(typeof(OptionForm<TResult>), form));
    }

    /// <summary>Registers one type and its view.</summary>
    /// <param name="type">The type.</param>
    /// <param name="view">The view.</param>
    private void _Add(PopupType type, PopupViewEntry view)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (_Web.IsFrozen)
        {
            throw new InvalidOperationException("The application builder is frozen: Build() ran.");
        }

        if (!_Registry.TryAdd(type, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        _Web.Popups.AddRange([new KeyValuePair<string, PopupViewEntry>(type.Id, view)]);
    }
}

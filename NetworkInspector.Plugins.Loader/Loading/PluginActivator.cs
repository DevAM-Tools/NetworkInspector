// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// Creates plugin objects from entry types and describes failures in one line. Every failure of third-party code — a
/// missing dependency, a throwing static or instance constructor — becomes a reason text, never an exception for the
/// caller. The constructor runs on the calling thread; the loader bounds it by running this on a pool thread through
/// <see cref="PluginCalls"/> (<c>plugins.callTimeout</c>). Stateless; thread-safe.
/// </summary>
internal static class PluginActivator
{
    #region Configuration and state

    /// <summary>The contract assembly's name for the reasons (no contract name as a literal).</summary>
    private static readonly string _AbstractionsName = typeof(IPluginModule).Assembly.GetName().Name ?? "the contract";

    #endregion

    #region Creating an entry instance

    /// <summary>Creates the plugin object of one entry type of a loaded plugin assembly.</summary>
    /// <param name="assembly">The loaded plugin assembly.</param>
    /// <param name="entryTypeName">Full name of the entry type, as found by the scan.</param>
    /// <param name="plugin">The new plugin object; <see langword="null"/> on failure.</param>
    /// <param name="reason">Why no plugin was created; <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when <paramref name="plugin"/> is set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="assembly"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entryTypeName"/> is <see langword="null"/> or
    /// empty.</exception>
    internal static bool TryCreate(Assembly assembly, string entryTypeName, [NotNullWhen(
        true)] out IPluginModule? plugin,
        [NotNullWhen(false)] out string? reason)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentException.ThrowIfNullOrEmpty(entryTypeName);
        plugin = null;
        Type? type;
        try
        {
            type = assembly.GetType(entryTypeName, throwOnError: false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Resolving the type touches its base types and interfaces, which may live in a dependency that is missing.
            reason = "entry type could not be loaded: " + PluginFailures.Describe(ex);
            return false;
        }

        if (type is null)
        {
            reason = Invariant($"Entry type '{entryTypeName}' was not found in the plugin assembly.");
            return false;
        }

        return TryCreate(type, out plugin, out reason);
    }

    /// <summary>Creates the plugin object of one entry type (a built-in, or a type found in a plugin
    /// assembly).</summary>
    /// <param name="type">The entry type.</param>
    /// <param name="plugin">The new plugin object; <see langword="null"/> on failure.</param>
    /// <param name="reason">Why no plugin was created; <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when <paramref name="plugin"/> is set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    internal static bool TryCreate(Type type, [NotNullWhen(true)] out IPluginModule? plugin, [NotNullWhen(
        false)] out string? reason)
    {
        ArgumentNullException.ThrowIfNull(type);

        // First find the constructor. This only inspects the type (no plugin code runs), but it may load base types and
        // interfaces, which can fail for foreign code.
        plugin = null;
        ConstructorInfo? constructor;
        try
        {
            if (!_TryFindConstructor(type, out constructor, out reason))
            {
                return false;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A missing dependency of a base type or interface, or another reflection failure over foreign code: a
            // failure of
            // this plugin only.
            reason = "entry type could not be loaded: " + PluginFailures.Describe(ex);
            return false;
        }

        // Then run the constructor (plugin code, including the static constructor on first use). Each catch below names
        // the
        // stage that failed, so the plugin author can tell a throwing constructor from a missing dependency.
        try
        {
            plugin = (IPluginModule)constructor.Invoke(null);
            reason = null;
            return true;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            // The reflection wrapper says nothing; the inner exception is the plugin's own failure. A failing static
            // constructor can arrive wrapped (here) or bare (next catch), so both shapes give the same reason.
            Exception inner = ex.InnerException;
            reason = inner is TypeInitializationException
                ? "static constructor threw: " + PluginFailures.Describe(inner.InnerException ?? inner)
                : "constructor threw: " + PluginFailures.Describe(inner);
        }
        catch (TypeInitializationException ex)
        {
            reason = "static constructor threw: " + PluginFailures.Describe(ex.InnerException ?? ex);
        }
        catch (Exception ex) when (_IsLoadFailure(ex))
        {
            // A dependency of the constructor's body is missing or unreadable (reported by the JIT, not wrapped).
            reason = "constructor could not run: " + PluginFailures.Describe(ex);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Anything else the reflection call reports: still a failure of this plugin, never the end of the load.
            reason = "constructor could not run: " + PluginFailures.Describe(ex);
        }

        plugin = null;
        return false;
    }

    #endregion

    #region Constructor lookup and load failures

    /// <summary>Checks the entry type against the loaded contract; returns the public parameterless
    /// constructor.</summary>
    /// <param name="type">The entry type.</param>
    /// <param name="constructor">The constructor; <see langword="null"/> on failure.</param>
    /// <param name="reason">Why no constructor was found; <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when <paramref name="constructor"/> is set.</returns>
    private static bool _TryFindConstructor(Type type, [NotNullWhen(true)] out ConstructorInfo? constructor,
        [NotNullWhen(false)] out string? reason)
    {
        constructor = null;

        // A plugin that ships its own copy of the contract fails this check: its IPluginModule is another type. The
        // load
        // context normally prevents that by taking the contract from the application, so this is the guard behind that
        // rule;
        // the metadata scan matched the interface by name only, and this check is what proves type identity.
        if (!typeof(IPluginModule).IsAssignableFrom(type))
        {
            reason = Invariant($"Entry type '{type.FullName}' does not implement the loaded IPluginModule; the plugin ships its own copy of {_AbstractionsName}.");
            return false;
        }

        // Only a public instance constructor without parameters, as the entry point contract states; a plugin with
        // another
        // constructor shape gets the reason below instead of a reflection exception.
        constructor = type.GetConstructor(BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes);
        if (constructor is null)
        {
            reason = Invariant($"Entry type '{type.FullName}' needs a public parameterless constructor.");
            return false;
        }

        reason = null;
        return true;
    }

    /// <summary>Failures that mean "this code cannot be loaded here" rather than "this code ran and failed".</summary>
    /// <param name="exception">The exception thrown by the reflection call.</param>
    /// <returns><see langword="true"/> for the load-failure types.</returns>
    private static bool _IsLoadFailure(Exception exception) =>
        exception is FileLoadException
            or FileNotFoundException
            or BadImageFormatException
            or TypeLoadException
            or MemberAccessException;

    #endregion
}

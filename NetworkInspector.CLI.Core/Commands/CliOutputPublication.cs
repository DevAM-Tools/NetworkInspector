// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Commands;

/// <summary>Owns a staging folder for one output at a time. Only a finished split reaches its public name.</summary>
/// <remarks>The command drives this object on one thread. Each run has its own folder on the destination
/// volume.</remarks>
internal sealed class CliOutputPublication(bool isDirectory, bool overwrite, TextWriter error) : IDisposable
{
    #region Split publication

    private string? _Folder;
    private string? _Destination;
    private string? _Stage;

    /// <summary>Checks the public destination and gives the exporter a private path with the same name and
    /// extension.</summary>
    internal string Begin(string path)
    {
        Dispose();
        if (!ExportTargets.TryCheck(path, isDirectory, overwrite, out string? destination, out PluginError? problem))
        {
            throw new InvalidOperationException(CliCommandSupport.TargetText(problem, path));
        }

        string parent = Path.GetDirectoryName(destination)!; // TryCheck requires a parent.
        _Folder = Path.Join(parent, ".ni-stage-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(_Folder);
        _Destination = destination;
        _Stage = Path.Join(_Folder, Path.GetFileName(destination));
        return _Stage;
    }

    /// <summary>Publishes after the exporter finished and closed every handle. Failure preserves unrelated
    /// output.</summary>
    internal void Publish()
    {
        string stage = _Stage ?? throw new InvalidOperationException("No output is staged.");
        string destination = _Destination!; // Begin sets both names.
        if (!isDirectory)
        {
            File.Move(stage, destination, overwrite);
            Dispose();
            return;
        }

        // Directory replacement needs a recoverable backup. Move it aside only for the duration of publication.
        if (!ExportTargets.TryPrepare(destination, true, overwrite, out _, out TargetReplacement? previous,
            out PluginError? problem))
        {
            throw new IOException(CliCommandSupport.TargetText(problem, destination));
        }

        try
        {
            Directory.Move(stage, destination);
        }
        catch
        {
            _Report(previous?.Restore());
            throw;
        }

        _Report(previous?.Settle());
        Dispose();
    }

    /// <summary>Removes only this run's staging folder, including partial files left by a failed factory.</summary>
    public void Dispose()
    {
        if (_Folder is not null)
        {
            _Report(ExportTargets.DeletePartial(_Folder, true));
            _Folder = null;
            _Destination = null;
            _Stage = null;
        }
    }

    /// <summary>Reports best-effort cleanup independently from the original operation.</summary>
    private void _Report(string? problem)
    {
        if (problem is not null)
        {
            error.WriteLine("Warning: " + problem);
        }
    }

    #endregion
}

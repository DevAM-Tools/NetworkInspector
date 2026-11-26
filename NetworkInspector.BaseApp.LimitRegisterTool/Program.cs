// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.BaseApp.LimitRegisterTool;

/// <summary>Writes <c>docs/limits/base-app.md</c>:
/// <c>dotnet run --project NetworkInspector.BaseApp.LimitRegisterTool -c Release -- docs/limits/base-app.md</c>.</summary>
/// <remarks>Sync: NetworkInspector.BaseApp.Core.Tests/Composition/LimitRegisterTests.cs (the same catalog and title).</remarks>
public static class Program
{
    /// <summary>The title of the base register.</summary>
    public const string Title = "Base application limits";

    /// <summary>Renders the base catalog and writes it, UTF-8 without a byte order mark.</summary>
    /// <param name="args">One argument: the output file.</param>
    /// <returns>0 written, 2 usage problem.</returns>
    public static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length != 1)
        {
            Console.Error.WriteLine("Usage: NetworkInspector.BaseApp.LimitRegisterTool <output file>");
            return 2;
        }

        // BaseAppLimits.All already lists the plugin and job limits; the register writes each key once.
        string text = LimitRegister.Render(Title, BaseAppLimits.All);
        File.WriteAllText(args[0], text, new UTF8Encoding(false));
        return 0;
    }
}

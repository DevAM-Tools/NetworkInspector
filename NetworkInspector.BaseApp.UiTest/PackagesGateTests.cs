// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest;

/// <summary>The packed base works in an empty project.</summary>
/// <remarks>Release gate: restores and builds a new project from the packed packages; never in the default run.
/// Sync: NetworkInspector.BaseApp/README.md § Quickstart (the project file, <c>Program.cs</c>, and
/// <c>HelloPage.razor</c> are the
/// constants below; a change is made in both).</remarks>
[Explicit]
[Property("Gate", "release")]
[Category("Slow")] // Slow by design: a restore and a build of a new project, and its process with a browser.
[NotInParallel] // The restore and build of the empty project load the machine.
public sealed class PackagesGateTests : JourneyTest
{
    /// <summary>The project file of the README quickstart; <c>{V}</c> is the package version.</summary>
    private const string _ProjectFile = """
        <Project Sdk="Microsoft.NET.Sdk.Web">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
            <Nullable>enable</Nullable>
            <ImplicitUsings>enable</ImplicitUsings>
            <Authors>Example</Authors>
            <PackageLicenseExpression>MIT</PackageLicenseExpression>
            <Copyright>Copyright (c) 2026 Example</Copyright>
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="NetworkInspector.BaseApp" Version="{V}" />
            <PackageReference Include="NetworkInspector.Licensing.Build" Version="{V}" />
          </ItemGroup>
        </Project>
        """;

    /// <summary>The <c>Program.cs</c> of the README quickstart.</summary>
    private const string _Program = """
        using NetworkInspector.BaseApp;
        using NetworkInspector.BaseApp.Components.Shared;
        using NetworkInspector.BaseApp.Core;
        using NetworkInspector.BaseApp.Core.Texts;
        using NetworkInspector.BaseApp.Core.Ui;

        namespace Empty.Application;

        public static class Program
        {
            public static async Task<int> Main(string[] args)
            {
                BaseApplicationBuilder builder = BaseApplication.CreateBuilder(args,
                    ApplicationIdentity.FromEntryAssembly("Empty.Application", "Empty Application", "EmptyApplication"));
                builder.Pages.Add<HelloPage>(new PageDeclaration("hello", LocalText.Fixed("Hello"), Icons.Home, MenuPlace.Application, 10,
                    ReachableBeforeAcceptance: false, ParametersType: null, Owner: "Empty Application"));
                return await builder.Build().RunAsync();
            }
        }
        """;

    /// <summary>The page of the README quickstart.</summary>
    private const string _HelloPage = "<p>Hello</p>\n";

    /// <summary>Runs <c>dotnet</c> in a folder; one argument per entry, no shell; the child loses the MSBuild variables
    /// of this
    /// process, so it runs a clean SDK build.</summary>
    /// <param name="folder">The working folder.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The exit code and the output.</returns>
    private static async Task<(int Code, string Output)> _DotnetAsync(string folder, params string[] arguments)
    {
        ProcessStartInfo start = new("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = folder,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        _ = start.Environment.Remove("MSBuildSDKsPath");
        _ = start.Environment.Remove("MSBUILD_EXE_PATH");
        _ = start.Environment.Remove("MSBuildExtensionsPath");
        using Process process = Process.Start(start) ?? throw new InvalidOperationException("dotnet did not start.");
        using CancellationTokenSource timeout = new(TimeSpan.FromMinutes(10));
        Task<string> output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        Task<string> error = process.StandardError.ReadToEndAsync(timeout.Token);
        await process.WaitForExitAsync(timeout.Token);
        return (process.ExitCode, string.Concat(await output, await error));
    }

    /// <summary>The repository root above the test binaries.</summary>
    /// <returns>The folder.</returns>
    private static string _RepositoryRoot()
    {
        string folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "NetworkInspector.slnx")))
        {
            folder = Path.GetDirectoryName(folder.TrimEnd(Path.DirectorySeparatorChar))
                ?? throw new InvalidOperationException("No repository root.");
        }

        return folder;
    }

    [Test, Property("Card", "TEST-BASE-PACKAGES")]
    public async Task EmptyProjectFromPackagesShowsShell()
    {
        // The release folder of this build's version (the repository builds every project with one version).
        string version = typeof(PackagesGateTests).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
            .InformationalVersion
            .Split('+')[0];
        string release = Path.Combine(_RepositoryRoot(), "artifacts", version);
        if (!File.Exists(Path.Combine(release, Invariant($"NetworkInspector.BaseApp.{version}.nupkg"))))
        {
            throw new InvalidOperationException("Run dotnet pack NetworkInspector.slnx -c Release first.");
        }

        // An empty project outside the repository (no Directory.*.props applies) from the README quickstart.
        // The project in its own folder; the private packages folder beside it, because the Web SDK takes every file
        // below the
        // project folder as content of the project.
        string temp = TestRunTemp.CreateFolder("ni-empty-app-").FullName;
        string empty = Path.Combine(temp, "app");
        _ = Directory.CreateDirectory(empty);
        try
        {
            (int created, string createOutput) = await _DotnetAsync(empty, "new", "web", "-n", "Empty.Application", "-o", empty);
            await File.WriteAllTextAsync(Path.Combine(empty, "Empty.Application.csproj"), _ProjectFile.Replace("{V}", version, StringComparison
                .Ordinal));
            await File.WriteAllTextAsync(Path.Combine(empty, "Program.cs"), _Program);
            await File.WriteAllTextAsync(Path.Combine(empty, "HelloPage.razor"), _HelloPage);

            // A private packages folder keeps the user's package cache from serving an older build of the same version.
            (int restored, string restoreOutput) = await _DotnetAsync(empty, "restore", empty, Invariant($"-p:RestoreAdditionalProjectSources={release}"),
                Invariant($"-p:RestorePackagesPath={Path.Combine(temp, "packages")}"));
            (int built, string buildOutput) = await _DotnetAsync(empty, "build", empty, "-c", "Release", "--no-restore", "-nologo",
                "--disable-build-servers");
            await Assert.That(created).IsEqualTo(0).Because(createOutput);
            await Assert.That(restored).IsEqualTo(0).Because(restoreOutput);
            await Assert.That(built).IsEqualTo(0).Because(buildOutput);

            // Run it; the address is the first output line that names the loopback host.
            string executable = Path.Combine(empty, "bin", "Release", "net10.0", OperatingSystem.IsWindows() ? "Empty.Application.exe" : "Empty.Application");
            ProcessStartInfo start = new(executable)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                CreateNoWindow = true,
            };
            foreach (string argument in (string[])["--no-browser", "--settings-path", Path.Combine(temp, "settings")])
            {
                start.ArgumentList.Add(argument);
            }

            using Process app = Process.Start(start) ?? throw new InvalidOperationException("The empty application did not start.");
            try
            {
                string? line;
                Uri? address = null;
                while (address is null && (line = await app.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan
                    .FromSeconds(60))) is not null)
                {
                    if (line.Contains("http://127.0.0.1:", StringComparison.Ordinal))
                    {
                        address = new Uri(line[line.IndexOf("http://", StringComparison.Ordinal)..].Trim());
                    }
                }

                await Assert.That(address).IsNotNull();
                _ = await Page.GotoAsync(address!.AbsoluteUri);
                await Page.Locator(".ni-shell").WaitForAsync(new() { Timeout = 30_000 });
                string title = await Page.TitleAsync();

                // The shell's frame: the page rail and the one app-menu button.
                await Page.SetViewportSizeAsync(1280, 900);
                bool rail = await Page.Locator(".ni-rail").IsVisibleAsync();
                int appMenu = await Shells.AppMenuButton(Page).CountAsync();

                // End it as an agent would: accept the licenses, then app.exit with confirm.
                using HttpClient http = new() { BaseAddress = new Uri(address.GetLeftPart(UriPartial.Authority)) };
                using JsonDocument read = JsonDocument.Parse(await (await http.PostAsync(new Uri("/api/commands/license.read", UriKind.Relative),
                    new StringContent("{}", Encoding.UTF8, "application/json"))).Content.ReadAsStringAsync());
                string hash = read.RootElement.GetProperty("result").GetProperty("hash").GetString()!;
                using HttpResponseMessage accepted = await http.PostAsync(new Uri("/api/commands/license.accept", UriKind.Relative),
                    new StringContent(Invariant($"{{\"hash\":\"{hash}\"}}"), Encoding.UTF8, "application/json"));
                using HttpResponseMessage exit = await http.PostAsync(new Uri("/api/commands/app.exit?confirm=true", UriKind.Relative),
                    new StringContent("{}", Encoding.UTF8, "application/json"));
                await app.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));

                await Assert.That(title).IsEqualTo("Empty Application");
                await Assert.That(rail).IsTrue();
                await Assert.That(appMenu).IsEqualTo(1);
                await Assert.That(accepted.StatusCode).IsEqualTo(HttpStatusCode.OK);
                await Assert.That(exit.StatusCode).IsEqualTo(HttpStatusCode.OK);
                await Assert.That(app.ExitCode).IsEqualTo(0);
            }
            finally
            {
                if (!app.HasExited)
                {
                    app.Kill(entireProcessTree: true);
                }
            }
        }
        finally
        {
            try
            {
                Directory.Delete(temp, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A build server or scanner may still hold a file; the folder lies in the system temp area.
            }
        }
    }
}

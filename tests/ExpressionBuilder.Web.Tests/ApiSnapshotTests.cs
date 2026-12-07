namespace ExpressionBuilder.Web.Tests;

using System.Diagnostics;

/// <summary>
/// The public API check in docs/standards/testing.md snapshots this project's build output, because it
/// is the one that holds every package. These hold the command it documents to that.
/// </summary>
public class ApiSnapshotTests
{
    [Fact(
        DisplayName = "Every package under src is in the folder the snapshot is taken from"
    )]
    public void OutputHoldsEveryPackage()
    {
        var src = Path.Combine(RepositoryRoot(), "src");

        var packages = Directory
            .EnumerateFiles(src, "*.csproj", SearchOption.AllDirectories)
            .Where(p => !p.Contains("node_modules"))
            .Where(p => !File.ReadAllText(p).Contains("<IsPackable>false"))
            .Select(p =>
                $"TopMarksDevelopment.{Path.GetFileNameWithoutExtension(p)}"
            )
            .ToList();

        Assert.Contains("TopMarksDevelopment.ExpressionBuilder.Web", packages);

        var missing = packages
            .Where(p =>
                !File.Exists(Path.Combine(AppContext.BaseDirectory, $"{p}.dll"))
            )
            .ToList();

        Assert.True(
            missing.Count == 0,
            "Not in this build output, so not in the API snapshot: "
                + string.Join(", ", missing)
        );
    }

    [Fact(
        DisplayName = "The snapshot reads the Web package, whose types build on ASP.NET Core"
    )]
    public async Task SnapshotIncludesWebPackage()
    {
        var (exitCode, output, error) = await RunSnapshot(
            AppContext.BaseDirectory
        );

        Assert.True(exitCode == 0, error);
        Assert.Contains(
            "T TopMarksDevelopment.ExpressionBuilder.Web.FilterBuilderTagHelper : "
                + "Microsoft.AspNetCore.Razor.TagHelpers.TagHelper",
            output
        );
        Assert.Contains(
            "T TopMarksDevelopment.ExpressionBuilder.Filter`1",
            output
        );
    }

    [Fact(
        DisplayName = "The snapshot fails, rather than printing nothing, when no assembly matches"
    )]
    public async Task SnapshotFailsWhenNothingMatches()
    {
        var (exitCode, output, error) = await RunSnapshot(
            AppContext.BaseDirectory,
            "^NoSuchAssembly$"
        );

        Assert.Equal(1, exitCode);
        Assert.Empty(output);
        Assert.Contains("No assembly", error);
    }

    static async Task<(int ExitCode, string Output, string Error)> RunSnapshot(
        params string[] arguments
    )
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        start.ArgumentList.Add(FindTool());

        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start)!;

        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync();

        return (process.ExitCode, await output, await error);
    }

    /// <summary>
    /// The tool is built in the same configuration and framework as this project (see the project
    /// reference that guarantees it is built first).
    /// </summary>
    static string FindTool()
    {
        var output = new DirectoryInfo(
            AppContext.BaseDirectory.TrimEnd('/', '\\')
        );

        var tool = Path.Combine(
            RepositoryRoot(),
            "tools",
            "ExpressionBuilder.ApiSnapshot",
            "bin",
            output.Parent!.Name,
            output.Name,
            "ExpressionBuilder.ApiSnapshot.dll"
        );

        Assert.True(
            File.Exists(tool),
            $"The snapshot tool was not built: {tool}"
        );

        return tool;
    }

    static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (
            directory != null
            && !File.Exists(
                Path.Combine(directory.FullName, "ExpressionBuilder.sln")
            )
        )
            directory = directory.Parent;

        Assert.NotNull(directory);

        return directory.FullName;
    }
}

using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

// Prints the public API of the Expression Builder assemblies in a folder, one member per line and
// sorted, so two builds can be compared with a plain diff:
//
//   dotnet run --project tools/ExpressionBuilder.ApiSnapshot -- <folder> [assembly-name-regex] > api.txt
//
// The folder is any build output that holds the assemblies; tests/ExpressionBuilder.Web.Tests/bin/
// Debug/net10.0 holds every package. It reads them without loading them, so it works on assemblies
// that fail to run.
// Assembly names are matched with a regular expression; the default is every Expression Builder package.
if (args.Length < 1)
{
    Console.Error.WriteLine(
        "Usage: ApiSnapshot <folder> [assembly-name-regex]"
    );

    return 1;
}

var folder = args[0];
var pattern = new Regex(
    args.Length > 1 ? args[1] : @"^TopMarksDevelopment\.ExpressionBuilder"
);

var frameworks = new List<string> { RuntimeEnvironment.GetRuntimeDirectory() };

foreach (var name in FrameworksNamedIn(folder))
{
    var directory = FindFramework(name);

    if (directory == null)
    {
        Console.Error.WriteLine(
            $"The shared framework {name}, which {folder} runs on, is not installed."
        );

        return 1;
    }

    frameworks.Add(directory);
}

var resolver = new PathAssemblyResolver(
    Directory
        .GetFiles(folder, "*.dll")
        .Concat(frameworks.SelectMany(f => Directory.GetFiles(f, "*.dll")))
);

using var context = new MetadataLoadContext(resolver);
var lines = new SortedSet<string>(StringComparer.Ordinal);
var read = 0;

foreach (var file in Directory.GetFiles(folder, "*.dll"))
{
    if (!pattern.IsMatch(Path.GetFileNameWithoutExtension(file)))
        continue;

    read++;

    foreach (var type in context.LoadFromAssemblyPath(file).GetExportedTypes())
    {
        var interfaces = type.GetInterfaces()
            .Select(i => i.FullName ?? i.Name)
            .Order(StringComparer.Ordinal);

        lines.Add(
            $"T {type.FullName} : {type.BaseType?.FullName} [{string.Join(",", interfaces)}]"
        );

        var members = type.GetMembers(
            BindingFlags.Public
                | BindingFlags.NonPublic
                | BindingFlags.Instance
                | BindingFlags.Static
                | BindingFlags.DeclaredOnly
        );

        foreach (var member in members)
            switch (member)
            {
                case MethodBase method when method.IsPublic || method.IsFamily:
                    var returns = method is MethodInfo info
                        ? info.ReturnType.ToString()
                        : "ctor";
                    var generics = method.IsGenericMethod
                        ? "<"
                            + string.Join(
                                ",",
                                method.GetGenericArguments().Select(g => g.Name)
                            )
                            + ">"
                        : "";
                    var parameters = string.Join(
                        ", ",
                        method
                            .GetParameters()
                            .Select(p => $"{p.ParameterType} {p.Name}")
                    );

                    lines.Add(
                        $"M {type.FullName}::{method.Name}{generics}({parameters}) : {returns}"
                    );
                    break;

                case PropertyInfo
                or FieldInfo
                or EventInfo:
                    lines.Add($"P {type.FullName}::{member.Name}");
                    break;
            }
    }
}

// An empty snapshot diffs as "everything was removed" at best, and as no change at worst.
if (read == 0)
{
    Console.Error.WriteLine($"No assembly in {folder} matches {pattern}.");

    return 1;
}

foreach (var line in lines)
    Console.WriteLine(line);

return 0;

// The Web package references ASP.NET Core, which is a shared framework of its own beside .NET's,
// not files in the build output. The output's *.runtimeconfig.json files name the frameworks it
// runs on.
static IEnumerable<string> FrameworksNamedIn(string folder)
{
    var names = new SortedSet<string>(StringComparer.Ordinal);

    foreach (var file in Directory.GetFiles(folder, "*.runtimeconfig.json"))
    {
        using var json = JsonDocument.Parse(File.ReadAllText(file));

        if (!json.RootElement.TryGetProperty("runtimeOptions", out var options))
            continue;

        var frameworks = new List<JsonElement>();

        if (options.TryGetProperty("framework", out var single))
            frameworks.Add(single);

        if (options.TryGetProperty("frameworks", out var many))
            frameworks.AddRange(many.EnumerateArray());

        foreach (var framework in frameworks)
            if (framework.TryGetProperty("name", out var name))
                names.Add(name.GetString()!);
    }

    return names;
}

// Shared frameworks sit side by side (dotnet/shared/<name>/<version>), so look beside the one this
// tool runs on: the same version if it is there (an SDK installs them in step), or else the newest
// of the same major version.
static string? FindFramework(string name)
{
    var runtime = new DirectoryInfo(
        RuntimeEnvironment
            .GetRuntimeDirectory()
            .TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar
            )
    );
    var versions = new DirectoryInfo(
        Path.Combine(runtime.Parent!.Parent!.FullName, name)
    );

    if (!versions.Exists)
        return null;

    var same = Path.Combine(versions.FullName, runtime.Name);

    if (Directory.Exists(same))
        return same;

    var major = ParseVersion(runtime.Name)?.Major;

    return versions
        .GetDirectories()
        .Select(d => (Directory: d, Version: ParseVersion(d.Name)))
        .Where(d => d.Version?.Major == major)
        .OrderByDescending(d => d.Version)
        .Select(d => d.Directory.FullName)
        .FirstOrDefault();
}

static Version? ParseVersion(string name) =>
    Version.TryParse(name.Split('-')[0], out var version) ? version : null;

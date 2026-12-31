using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace Fdw.Abstractions.Tests;

/// <summary>
/// FDW-5470: an .Abstractions project ships no script, and a project that ships table scripts reaches the package that holds the row-level
/// security functions its policies call.
/// </summary>
public sealed class DatabaseScriptOwnershipGuardTests
{
    private const string Core = "Fdw.Services.Multitenancy.Database";

    [Fact]
    [Trait("Priority", "P0")]
    public void NoAbstractionsProjectShipsAScript()
    {
        var root = Root();
        var scripts = Projects(root)
            .Where(project => project.Key.EndsWith(".Abstractions", StringComparison.Ordinal))
            .SelectMany(project => Scripts(Path.GetDirectoryName(project.Value)!))
            .Select(script => Path.GetRelativePath(root, script))
            .ToList();

        scripts.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void EveryProjectThatShipsTableScriptsReachesTheSecurityFunctions()
    {
        var projects = Projects(Root());
        var owners = projects
            .Where(project => Directory.Exists(Path.Combine(Path.GetDirectoryName(project.Value)!, "Database"))
                && Scripts(Path.Combine(Path.GetDirectoryName(project.Value)!, "Database")).Any())
            .Select(project => project.Key)
            .ToList();

        owners.ShouldContain(Core);
        owners.Where(owner => !string.Equals(owner, Core, StringComparison.Ordinal) && !Reaches(projects, owner, Core)).ShouldBeEmpty();
    }

    private static Dictionary<string, string> Projects(string root) =>
        Directory.EnumerateFiles(Path.Combine(root, "src"), "*.csproj", SearchOption.AllDirectories)
            .ToDictionary(project => Path.GetFileNameWithoutExtension(project), project => project, StringComparer.Ordinal);

    private static IEnumerable<string> Scripts(string folder) =>
        Directory.EnumerateFiles(folder, "*.sql", SearchOption.AllDirectories)
            .Where(script => !Path.GetRelativePath(folder, script).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"));

    private static bool Reaches(Dictionary<string, string> projects, string from, string to)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var next = new Stack<string>();
        next.Push(from);
        while (next.Count > 0)
        {
            if (!projects.TryGetValue(next.Pop(), out var project))
                continue;

            foreach (var reference in XDocument.Load(project).Descendants()
                .Where(element => string.Equals(element.Name.LocalName, "ProjectReference", StringComparison.Ordinal))
                .Where(element => !string.Equals((string?)element.Attribute("OutputItemType"), "Analyzer", StringComparison.Ordinal))
                .Select(element => Path.GetFileNameWithoutExtension(((string)element.Attribute("Include")!).Replace('\\', '/'))))
            {
                if (seen.Add(reference))
                    next.Push(reference);
            }
        }

        return seen.Contains(to);
    }

    // public/ is the folder holding both Fdw.TargetFrameworks.props and src/.
    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Fdw.TargetFrameworks.props")) && Directory.Exists(Path.Combine(directory.FullName, "src")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the public folder above the test output directory.");
    }
}

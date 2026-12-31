using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace Fdw.Abstractions.Tests;

/// <summary>
/// FDW-5470: every project whose name ends in .Abstractions targets netstandard2.0 and nothing else, and references only .Abstractions
/// projects, apart from <see cref="AllowedReferences"/>.
/// </summary>
public sealed class AbstractionsTargetNetStandardGuardTests
{
    private const string Property = "$(FdwAbstractionsTargetFramework)";

    private const string Framework = "netstandard2.0";

    // The closed list of references to projects that are not .Abstractions (FDW-5470).
    private static readonly string[] AllowedReferences =
    [
        // The TypeCollection base types every Abstractions project declares its collections on.
        "Fdw.Collections",
        // The message types in the contracts of Abstractions projects.
        "Fdw.Messages",
        // The result types the contracts of Abstractions projects return.
        "Fdw.Results",
        // The compiler's union types. On net11.0 they come from the runtime; a netstandard2.0 build alone declares a second copy (CS0433).
        "Fdw.Unions",
    ];

    [Fact]
    [Trait("Priority", "P0")]
    public void EveryAbstractionsProjectTargetsNetStandardAlone()
    {
        var root = Root();
        var projects = new[] { "src", "tools" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.Abstractions.csproj", SearchOption.AllDirectories))
            .ToList();

        projects.ShouldNotBeEmpty();
        projects.Where(project => !TargetsNetStandardAlone(project))
            .Select(project => Path.GetRelativePath(root, project))
            .ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TheSharedPropertyIsNetStandard()
    {
        XDocument.Load(Path.Combine(Root(), "Fdw.TargetFrameworks.props"))
            .Descendants("FdwAbstractionsTargetFramework")
            .Select(element => element.Value)
            .ShouldHaveSingleItem()
            .ShouldBe(Framework);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void EveryAbstractionsProjectReferencesOnlyAbstractions()
    {
        var root = Root();
        var offending = new[] { "src", "tools" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.Abstractions.csproj", SearchOption.AllDirectories))
            .SelectMany(project => References(project)
                .Where(reference => !reference.EndsWith(".Abstractions", StringComparison.Ordinal) && !AllowedReferences.Contains(reference, StringComparer.Ordinal))
                .Select(reference => $"{Path.GetFileNameWithoutExtension(project)} -> {reference}"))
            .ToList();

        offending.ShouldBeEmpty();
    }

    // The names of the projects referenced as assemblies; an analyzer reference is not one.
    private static IEnumerable<string> References(string project) =>
        XDocument.Load(project).Descendants()
            .Where(element => string.Equals(element.Name.LocalName, "ProjectReference", StringComparison.Ordinal))
            .Where(element => !string.Equals((string?)element.Attribute("OutputItemType"), "Analyzer", StringComparison.Ordinal))
            .Select(element => Path.GetFileNameWithoutExtension(((string)element.Attribute("Include")!).Replace('\\', '/')));

    private static bool TargetsNetStandardAlone(string project)
    {
        var properties = XDocument.Load(project).Descendants().ToList();
        var frameworks = properties
            .Where(element => element.Name.LocalName is "TargetFramework" or "TargetFrameworks")
            .ToList();

        return frameworks.Count == 1
            && string.Equals(frameworks[0].Name.LocalName, "TargetFramework", StringComparison.Ordinal)
            && (string.Equals(frameworks[0].Value, Property, StringComparison.Ordinal)
                || string.Equals(frameworks[0].Value, Framework, StringComparison.Ordinal));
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

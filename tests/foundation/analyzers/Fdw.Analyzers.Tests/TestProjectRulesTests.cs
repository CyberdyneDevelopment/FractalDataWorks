using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis.Diagnostics;
using Shouldly;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The rules the test projects run (FDW-9841): FDW082 and FDW090 as errors, and each other rule of Fdw.Analyzers turned off by name in
/// <c>public/tests/.editorconfig</c>, so a new rule does not start to run on the tests with nobody having decided it.
/// </summary>
public class TestProjectRulesTests
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public void TheSettingsOfTheTestsStateEveryRule()
    {
        var stated = File.ReadAllLines(SettingsFile())
            .TakeWhile(line => !line.StartsWith("[foundation/", StringComparison.Ordinal))
            .Where(line => line.StartsWith("dotnet_diagnostic.", StringComparison.Ordinal));

        stated.ShouldBe(
            typeof(UnionValueReadAnalyzer).Assembly.GetTypes()
                .Where(type => !type.IsAbstract && typeof(DiagnosticAnalyzer).IsAssignableFrom(type))
                .SelectMany(type => ((DiagnosticAnalyzer)Activator.CreateInstance(type)!).SupportedDiagnostics)
                .Select(rule => rule.Id)
                .Distinct(StringComparer.Ordinal)
                .Select(id => string.Equals(id, UnionValueReadAnalyzer.DiagnosticId, StringComparison.Ordinal)
                    || string.Equals(id, CancellationTokenAnalyzer.UnusedDiagnosticId, StringComparison.Ordinal)
                    ? $"dotnet_diagnostic.{id}.severity = error"
                    : $"dotnet_diagnostic.{id}.severity = none"),
            ignoreOrder: true);
    }

    private static string SettingsFile()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, "tests", ".editorconfig");
            // The repository's root holds Directory.Build.props and src/, here and in the GitHub mirror.
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")) && Directory.Exists(Path.Combine(directory.FullName, "src")) && File.Exists(path))
            {
                return path;
            }
        }

        throw new InvalidOperationException("No tests/.editorconfig was found beside Directory.Build.props and src/ above '" + AppContext.BaseDirectory + "'.");
    }
}

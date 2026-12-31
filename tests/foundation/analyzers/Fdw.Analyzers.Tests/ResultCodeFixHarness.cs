using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// Runs the result-code fix on a source and compares what it leaves with the expected source, compiled against the real Fdw assemblies
/// (FDW-5478).
/// </summary>
/// <remarks>
/// <para>
/// No other code fix of this repository is applied by a test: the others assert their ids and that they offer Fix All. This one is
/// applied, one diagnostic at a time and through Fix All in the document, the project and the solution, and the result is compiled and
/// run through the analyzers again.
/// </para>
/// <para>
/// A rule is on where <paramref name="switchedOn"/> names it and off (<c>none</c>) otherwise, so a source states the diagnostics it
/// means with <c>{|ID:text|}</c> and the others stay silent. Line endings are normalized to <c>\n</c>, because a raw string takes the
/// line endings of the file it is in and the fix writes the document's.
/// </para>
/// </remarks>
internal static class ResultCodeFixHarness
{
    private static readonly string[] Rules = ["FDW064", "FDW065", "FDW066"];

    /// <summary>Runs the fix on one source.</summary>
    /// <param name="source">The source, with <c>{|ID:text|}</c> around each diagnostic the rules report.</param>
    /// <param name="fixedSource">The source as the fix is expected to leave it.</param>
    /// <param name="library">The source of the assembly the first references; <see langword="null"/> for none.</param>
    /// <param name="switchedOn">The ids of the rules that are on.</param>
    /// <returns>The task that runs the verification.</returns>
    public static Task Verify(string source, string fixedSource, string? library, params string[] switchedOn) =>
        Verify([source], [fixedSource], library, switchedOn);

    /// <summary>Runs the fix on several sources of one project.</summary>
    /// <param name="sources">The sources, one document each, with <c>{|ID:text|}</c> around each diagnostic.</param>
    /// <param name="fixedSources">The sources as the fix is expected to leave them, in the same order.</param>
    /// <param name="library">The source of the assembly the first references; <see langword="null"/> for none.</param>
    /// <param name="switchedOn">The ids of the rules that are on.</param>
    /// <returns>The task that runs the verification.</returns>
    public static Task Verify(List<string> sources, List<string> fixedSources, string? library, string[] switchedOn) =>
        Run(sources, fixedSources, library, switchedOn, remains: false);

    /// <summary>Runs the fix on a source it must leave as it is, with the diagnostics marked in it still reported afterwards.</summary>
    /// <param name="source">The source, with <c>{|ID:text|}</c> around each diagnostic the rules report.</param>
    /// <param name="library">The source of the assembly the first references; <see langword="null"/> for none.</param>
    /// <param name="switchedOn">The ids of the rules that are on.</param>
    /// <returns>The task that runs the verification.</returns>
    public static Task VerifyNoFix(string source, string? library, params string[] switchedOn) =>
        Run([source], [source], library, switchedOn, remains: true);

    // Why the markup mode: for the fixed source the framework ignores the diagnostics the provider can fix, as it expects them fixed;
    // a source the fix cannot change still has them, and the test says so.
    private static async Task Run(List<string> sources, List<string> fixedSources, string? library, string[] switchedOn, bool remains)
    {
        Assert.Equal(sources.Count, fixedSources.Count);

        var test = new ResultCodeFixTest { ReferenceAssemblies = FdwTestReferences.Framework };
        test.TestState.AdditionalReferences.AddRange(FdwTestReferences.All);
        test.TestState.AnalyzerConfigFiles.Add(("/.editorconfig", EditorConfig(switchedOn)));

        if (remains)
        {
            test.FixedState.MarkupHandling = MarkupMode.Allow;
        }

        test.TestCode = Lf(sources[0]);
        test.FixedCode = Lf(fixedSources[0]);
        for (var index = 1; index < sources.Count; index++)
        {
            var name = "/0/Document" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".cs";
            test.TestState.Sources.Add((name, Lf(sources[index])));
            test.FixedState.Sources.Add((name, Lf(fixedSources[index])));
        }

        if (library is not null)
        {
            var project = test.TestState.AdditionalProjects["Library"];
            project.Sources.Add(("/Library/Library.cs", Lf(library)));
            project.ReferenceAssemblies = FdwTestReferences.Framework;
            project.AdditionalReferences.AddRange(FdwTestReferences.All);
            test.TestState.AdditionalProjectReferences.Add("Library");
        }

        await test.RunAsync(TestContext.Current.CancellationToken);
    }

    private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string EditorConfig(string[] switchedOn) =>
        "root = true\n\n[*.cs]\n" + string.Concat(Rules.Select(id =>
            "dotnet_diagnostic." + id + ".severity = " + (switchedOn.Contains(id, StringComparer.Ordinal) ? "error" : "none") + "\n"));
}

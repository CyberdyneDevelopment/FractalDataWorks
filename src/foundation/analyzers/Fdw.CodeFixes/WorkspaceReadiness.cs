using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Fdw.CodeFixes;

/// <summary>
/// Whether the projects a Fix All is about to read are in a state where the analyzers' diagnostics can be believed (FDW-5671).
/// </summary>
/// <remarks>
/// <para>
/// Why the fix asks before it computes: a method's declared list is worked out from the lists of what it calls, and what it calls is
/// resolved by the compilation. A project that does not compile resolves some calls to nothing, and a generator that fails leaves out
/// the members it would have written, which makes every method that uses one of them undecidable. A run over such a set would write
/// lists that are wrong or missing and call it done. A generator that fails in a workspace is not in the compilation's diagnostics at
/// all (FDW-5702): Roslyn reports it only on the generator driver's result, so the generators are run again here, over the compilation
/// without the sources they wrote, and each result is read.
/// </para>
/// <para>
/// What counts: a compile error, a generator that threw, and a diagnostic of error severity that a generator reported. What does not:
/// a warning, an Info diagnostic (the collection generators print TC013 as Info for an option whose Id cannot be read) and a hidden
/// one. A refusal names the project and says what stopped it, so whoever runs the fix knows what to repair.
/// </para>
/// </remarks>
internal static class WorkspaceReadiness
{
    // Why three: a project that fails usually fails the same way many times, and the first few say which way.
    private const int ErrorsShown = 3;

    /// <summary>The reasons the projects cannot be read, one line each, naming the project; empty when every project is ready.</summary>
    /// <param name="projects">The projects the Fix All reads.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusals.</returns>
    public static async Task<ImmutableArray<string>> Refusals(IEnumerable<Project> projects, CancellationToken cancellationToken)
    {
        var refusals = ImmutableArray.CreateBuilder<string>();
        foreach (var project in projects)
        {
            await Check(project, refusals, cancellationToken).ConfigureAwait(false);
        }

        return refusals.ToImmutable();
    }

    private static async Task Check(Project project, ImmutableArray<string>.Builder refusals, CancellationToken cancellationToken)
    {
        if (await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
        {
            refusals.Add("project " + project.Name + " has no compilation");
            return;
        }

        var errors = compilation.GetDiagnostics(cancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToList();
        if (errors.Count > 0)
        {
            refusals.Add("project " + project.Name + " does not compile: " + errors.Count + " error(s), the first " + Math.Min(errors.Count, ErrorsShown) + ": " + Described(errors));
        }

        await CheckGenerators(project, compilation, refusals, cancellationToken).ConfigureAwait(false);
    }

    // Why the sources the generators wrote are taken out first: the workspace's compilation already holds them, and a generator run over
    // its own output writes the same names again.
    private static async Task CheckGenerators(Project project, Compilation compilation, ImmutableArray<string>.Builder refusals, CancellationToken cancellationToken)
    {
        var generators = project.AnalyzerReferences.SelectMany(reference => reference.GetGenerators(LanguageNames.CSharp)).ToImmutableArray();
        if (generators.IsEmpty)
        {
            return;
        }

        var written = new List<SyntaxTree>();
        foreach (var document in await project.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false))
        {
            if (await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false) is { } tree)
            {
                written.Add(tree);
            }
        }

        var driver = CSharpGeneratorDriver
            .Create(generators, project.AnalyzerOptions.AdditionalFiles, (CSharpParseOptions?)project.ParseOptions, project.AnalyzerOptions.AnalyzerConfigOptionsProvider)
            .RunGenerators(compilation.RemoveSyntaxTrees(written), cancellationToken);

        foreach (var result in driver.GetRunResult().Results)
        {
            var name = result.Generator.GetGeneratorType().Name;
            if (result.Exception is { } exception)
            {
                refusals.Add("project " + project.Name + ": the generator " + name + " threw " + exception.GetType().Name + ": " + exception.Message);
            }

            var reported = result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToList();
            if (reported.Count > 0)
            {
                refusals.Add("project " + project.Name + ": the generator " + name + " reported " + reported.Count + " error(s), the first " + Math.Min(reported.Count, ErrorsShown) + ": " + Described(reported));
            }
        }
    }

    private static string Described(List<Diagnostic> diagnostics) =>
        string.Join(" | ", diagnostics.Take(ErrorsShown).Select(diagnostic => diagnostic.Id + " " + diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture)));
}

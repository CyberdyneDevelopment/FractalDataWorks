using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>Small workspaces for the solver's tests: projects in dependency order with the FDW066 and FDW065 rules on.</summary>
internal static class SolverFixture
{
    /// <summary>The projects, in dependency order, each referencing every one before it; the second name is the assembly name.</summary>
    public static async Task<Solution> Build(AdhocWorkspace workspace, params (string Name, string AssemblyName, string Source)[] projects)
    {
        var framework = await FdwTestReferences.Framework.ResolveAsync(LanguageNames.CSharp, TestContext.Current.CancellationToken);
        var earlier = new List<ProjectId>();
        foreach (var (name, assemblyName, source) in projects)
        {
            earlier.Add(Add(workspace, name, assemblyName, source, framework, [.. earlier], []));
        }

        return workspace.CurrentSolution;
    }

    public static ProjectId Add(
        AdhocWorkspace workspace,
        string name,
        string assemblyName,
        string source,
        ImmutableArray<MetadataReference> framework,
        List<ProjectId> references,
        List<MetadataReference> extra)
    {
        var id = ProjectId.CreateNewId(name);
        workspace.AddProject(ProjectInfo.Create(
            id,
            VersionStamp.Create(),
            name,
            assemblyName,
            LanguageNames.CSharp,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                .WithSpecificDiagnosticOptions([
                    new KeyValuePair<string, ReportDiagnostic>(UndeclaredResultCodesAnalyzer.DiagnosticId, ReportDiagnostic.Error),
                    new KeyValuePair<string, ReportDiagnostic>(ReturnedCodeOutsideListAnalyzer.DiagnosticId, ReportDiagnostic.Error)]),
            metadataReferences: [.. framework, .. FdwTestReferences.All, .. extra],
            projectReferences: references.Select(project => new ProjectReference(project)).ToList()));
        workspace.AddDocument(id, name + ".cs", SourceText.From(source));
        return id;
    }

    /// <summary>What a run of the result-code fix does with each FDW066 member of the solution, under <paramref name="policy"/>.</summary>
    public static async Task<IReadOnlyList<Fdw.CodeFixes.ResultCodeFixMember>> Members(Solution solution, Fdw.CodeFixes.ContractMemberPolicy policy)
    {
        var diagnostics = new List<Diagnostic>();
        foreach (var project in solution.Projects)
        {
            var compilation = await project.GetCompilationAsync(TestContext.Current.CancellationToken);
            Assert.NotNull(compilation);
            var found = await compilation.WithAnalyzers([new UndeclaredResultCodesAnalyzer()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
            diagnostics.AddRange(found.Where(diagnostic => string.Equals(diagnostic.Id, UndeclaredResultCodesAnalyzer.DiagnosticId, StringComparison.Ordinal)));
        }

        return (await Fdw.CodeFixes.ResultCodeFixRun.ApplyAsync(solution, diagnostics, policy, TestContext.Current.CancellationToken)).Members;
    }

    public static async Task<string> TextOf(Solution solution, string project) =>
        (await solution.Projects.Single(candidate => string.Equals(candidate.Name, project, StringComparison.Ordinal)).Documents.Single().GetTextAsync(TestContext.Current.CancellationToken)).ToString();

    /// <summary>The FDW065 diagnostics of the solution: a list an override or implementation declares outside the one it is bound by.</summary>
    public static async Task<List<Diagnostic>> Outside(Solution solution)
    {
        var found = new List<Diagnostic>();
        foreach (var project in solution.Projects)
        {
            var compilation = await project.GetCompilationAsync(TestContext.Current.CancellationToken);
            Assert.NotNull(compilation);
            var all = await compilation.WithAnalyzers([new ReturnedCodeOutsideListAnalyzer()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
            found.AddRange(all.Where(diagnostic => string.Equals(diagnostic.Id, ReturnedCodeOutsideListAnalyzer.DiagnosticId, StringComparison.Ordinal)));
        }

        return found;
    }
}

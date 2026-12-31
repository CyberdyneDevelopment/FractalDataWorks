using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.ResultCodeReport;

/// <summary>Runs the result-code analyzers over the projects of a solution that hold files of the include folders (FDW-5794).</summary>
public static class ResultCodeAnalysis
{
    /// <summary>Finds the analyzers of Fdw.Analyzers that report the rules.</summary>
    /// <param name="ids">The rule ids.</param>
    /// <returns>The analyzers, or the ids no analyzer reports.</returns>
    public static (IReadOnlyList<DiagnosticAnalyzer> Analyzers, IReadOnlyList<string> NotReported) AnalyzersFor(IReadOnlyCollection<string> ids)
    {
        var found = new List<DiagnosticAnalyzer>();
        var reported = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in typeof(Fdw.Analyzers.UndeclaredResultCodesAnalyzer).Assembly.GetTypes()
                     .Where(type => !type.IsAbstract && type.IsSubclassOf(typeof(DiagnosticAnalyzer)) && type.GetCustomAttribute<DiagnosticAnalyzerAttribute>() is not null))
        {
            var analyzer = (DiagnosticAnalyzer)Activator.CreateInstance(type)!;
            var wanted = analyzer.SupportedDiagnostics.Select(descriptor => descriptor.Id).Where(id => ids.Contains(id, StringComparer.Ordinal)).ToList();
            if (wanted.Count > 0)
            {
                found.Add(analyzer);
                reported.UnionWith(wanted);
            }
        }

        return (found, [.. ids.Where(id => !reported.Contains(id))]);
    }

    /// <summary>The projects that hold at least one document of the include folders, each with the files it answers for.</summary>
    /// <param name="solution">The solution.</param>
    /// <param name="include">The include folders, as full paths ending in a separator.</param>
    /// <returns>The projects. No file is in two targets of one project file.</returns>
    /// <remarks>
    /// Why each file has one target (FDW-10152, FDW-10158): an attribute is written once in the shared file, so a method analysed for two targets is
    /// met twice. The newest target answers for every file it compiles, and an older one for the files the newer ones do not, such as the generated
    /// files of its own obj folder. The build runs the same rules over every target, so a list that does not cover an older one fails there.
    /// </remarks>
    public static IReadOnlyList<AnalysedProject> Scope(Solution solution, IReadOnlyList<string> include)
    {
        var projects = new List<AnalysedProject>();
        foreach (var targets in solution.Projects.GroupBy(project => (project.FilePath, Alone: project.FilePath is null ? project.Id : null)))
        {
            var read = new HashSet<string>(StringComparer.Ordinal);
            foreach (var project in targets.OrderByDescending(Newness))
            {
                var files = project.Documents.Select(document => document.FilePath).OfType<string>()
                    .Where(path => IsIncluded(path, include) && read.Add(path)).ToHashSet(StringComparer.Ordinal);
                if (files.Count > 0)
                {
                    projects.Add(new AnalysedProject(project.Id, files));
                }
            }
        }

        return projects;
    }

    // The compiler defines NET10_0_OR_GREATER for .NET 10 and each version after it, so the newest target has the most of them.
    private static int Newness(Project project) => project.ParseOptions is { } options
        ? options.PreprocessorSymbolNames.Count(symbol =>
            symbol.StartsWith("NET", StringComparison.Ordinal) && symbol.Length > 3 && char.IsAsciiDigit(symbol[3]) && symbol.EndsWith("_OR_GREATER", StringComparison.Ordinal))
        : 0;

    /// <summary>Whether a file is inside one of the include folders.</summary>
    /// <param name="path">The file path.</param>
    /// <param name="include">The include folders, as full paths ending in a separator.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsIncluded(string? path, IReadOnlyList<string> include) =>
        path is not null && include.Any(folder => System.IO.Path.GetFullPath(path).StartsWith(folder, StringComparison.Ordinal));

    /// <summary>Runs the analyzers over the projects and keeps the diagnostics of the rules that are in a file the project answers for.</summary>
    /// <param name="solution">The solution.</param>
    /// <param name="projects">The projects to analyse.</param>
    /// <param name="analyzers">The analyzers.</param>
    /// <param name="ids">The rule ids to keep.</param>
    /// <param name="parallel">How many projects are analysed at once.</param>
    /// <param name="progress">Called with a line after each project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The diagnostics.</returns>
    public static async Task<IReadOnlyList<Diagnostic>> Run(
        Solution solution,
        IReadOnlyList<AnalysedProject> projects,
        IReadOnlyList<DiagnosticAnalyzer> analyzers,
        IReadOnlyCollection<string> ids,
        int parallel,
        Action<string> progress,
        CancellationToken cancellationToken)
    {
        var found = new List<Diagnostic>();
        var gate = new SemaphoreSlim(parallel);
        var done = 0;
        await Task.WhenAll(projects.Select(async analysed =>
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var project = solution.GetProject(analysed.Id)!;
                if (await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
                {
                    return;
                }

                // Why the compilation and not the project's options: a workspace puts its own provider of tree options, read from the
                // editorconfig files, over the options of a project when it builds the compilation, so a provider set on the project is lost.
                // The provider is put over the built compilation, around the one the workspace made, so every other id keeps its severity.
                var forced = compilation.WithOptions(compilation.Options.WithSyntaxTreeOptionsProvider(new ForcedSeverityProvider(compilation.Options.SyntaxTreeOptionsProvider, ids)));
                var diagnostics = await forced
                    .WithAnalyzers([.. analyzers], project.AnalyzerOptions)
                    .GetAnalyzerDiagnosticsAsync(cancellationToken).ConfigureAwait(false);
                var kept = diagnostics.Where(diagnostic => ids.Contains(diagnostic.Id, StringComparer.Ordinal) && diagnostic.Location.SourceTree is { } tree && analysed.Files.Contains(tree.FilePath)).ToList();
                lock (found)
                {
                    found.AddRange(kept);
                    done++;
                    progress("analysed " + done + "/" + projects.Count + " " + project.Name + ": " + kept.Count + " diagnostics");
                }
            }
            finally
            {
                gate.Release();
            }
        })).ConfigureAwait(false);

        return found;
    }
}

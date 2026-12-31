using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.LogOwners;

/// <summary>
/// Makes each Log class of a solution generic over the class that logs through it (FDW-9710): it gives every <c>ILogger</c> the type of its owner, and
/// each call of a Log class the owner of the logger it passes.
/// </summary>
/// <remarks>
/// Why two passes: the owner a call writes is the <c>T</c> of the logger's type, which the compiler reads once every logger has one. What no rule decides,
/// such as a logger made with a category in text, is listed and left as it is, and so is each place that does not compile afterwards.
/// </remarks>
public static class LogOwnerRun
{
    /// <summary>Changes the solution in memory.</summary>
    /// <param name="solution">A solution that compiles, or one that compiles except where a package it was moved to takes a logger with an owner.</param>
    /// <param name="progress">Takes a line at each stage.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The changed solution and what is left to a person.</returns>
    public static async Task<LogOwnerResult> Run(Solution solution, Action<string> progress, CancellationToken cancellationToken)
    {
        var slots = new SlotCollector(solution, cancellationToken);
        await slots.Collect(cancellationToken).ConfigureAwait(false);
        progress(slots.Groups.Sum(group => group.Slots.Count) + " plain loggers in " + slots.Groups.Count + " groups");
        new OwnerResolver(slots).Resolve();

        var logClasses = await LogClasses(solution, cancellationToken).ConfigureAwait(false);
        var declarations = new DeclarationPass(solution, slots, cancellationToken);
        await declarations.Run(cancellationToken).ConfigureAwait(false);
        var typed = await declarations.Edits.Apply(solution, cancellationToken).ConfigureAwait(false);
        progress(declarations.Edits.Count + " places changed, " + declarations.Left.Count + " left; " + logClasses.Count + " Log classes");

        var calls = new CallPass(typed, logClasses, cancellationToken);
        await calls.Run(cancellationToken).ConfigureAwait(false);
        var changed = await calls.Edits.Apply(typed, cancellationToken).ConfigureAwait(false);
        progress(calls.Edits.Count + " calls changed, " + calls.Left.Count + " left");

        return new LogOwnerResult(changed, declarations.Edits.Count, calls.Edits.Count, [.. declarations.Left, .. calls.Left], await Errors(changed, cancellationToken).ConfigureAwait(false));
    }

    private static async Task<HashSet<string>> LogClasses(Solution solution, CancellationToken cancellationToken)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        var read = new HashSet<string>(StringComparer.Ordinal);
        foreach (var project in solution.Projects)
        {
            if (await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is { } compilation)
            {
                found.UnionWith(compilation.SourceModule.ReferencedAssemblySymbols
                    .Where(assembly => assembly.Locations.All(location => location.IsInMetadata) && read.Add(assembly.Name))
                    .SelectMany(LogClassesOf));
            }
        }

        foreach (var document in solution.Projects.SelectMany(project => project.Documents))
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root || await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model)
            {
                continue;
            }

            found.UnionWith(root.DescendantNodes().OfType<TypeDeclarationSyntax>()
                .Select(type => model.GetDeclaredSymbol(type, cancellationToken))
                .OfType<INamedTypeSymbol>()
                .Where(type => type.Arity == 0 && LoggerTypes.IsLogClass(type))
                .Select(type => type.Name));
        }

        return found;
    }

    // The Log classes of a package that are generic already, whose calls here do not write their owner yet.
    private static IEnumerable<string> LogClassesOf(IAssemblySymbol assembly) =>
        assembly.Modules.SelectMany(module => module.ReferencedAssemblies).Any(referenced => string.Equals(referenced.Name, "Fdw.MessageLogging.Abstractions", StringComparison.Ordinal))
            ? TypesOf(assembly.GlobalNamespace).Where(type => type.Arity > 0 && LoggerTypes.IsLogClass(type)).Select(type => type.Name)
            : [];

    private static IEnumerable<INamedTypeSymbol> TypesOf(INamespaceSymbol space) => space.GetTypeMembers().Concat(space.GetNamespaceMembers().SelectMany(TypesOf));

    private static async Task<IReadOnlyList<string>> Errors(Solution solution, CancellationToken cancellationToken)
    {
        var errors = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var project in solution.Projects)
        {
            if (await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            {
                continue;
            }

            foreach (var error in compilation.GetDiagnostics(cancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            {
                var line = error.Location.GetLineSpan();
                errors.Add(line.Path + ":" + (line.StartLinePosition.Line + 1) + " " + error.Id + " " + error.GetMessage(CultureInfo.InvariantCulture));
            }
        }

        return [.. errors];
    }
}

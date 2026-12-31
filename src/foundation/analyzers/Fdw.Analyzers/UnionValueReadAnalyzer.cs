using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Fdw.Analyzers;

/// <summary>
/// FDW082 (FDW-8772): a read of <c>Value</c> on a result union. On <c>Result</c>, <c>Result&lt;T&gt;</c> and <c>Unsuccessful</c> of Fdw.Results,
/// <c>Value</c> is the union's own member: the case it holds (a Success, a None, a Failure or a Cancelled), not the payload.
/// </summary>
/// <remarks>
/// <para>
/// Why it is needed: code written for 1.x read the payload as <c>r.Value</c>. On a <c>Result&lt;T&gt;</c>, <c>r.Value is { } v</c>,
/// <c>r.Value is null</c> and a pass of <c>r.Value</c> to an <c>object</c> parameter compile, and each reads the case where the payload was
/// meant. A member read through it (<c>r.Value!.Name</c>) fails to compile, and is reported too.
/// </para>
/// <para>
/// Another union that has <c>Failure</c> as a case is covered too (FDW-7475), such as the <c>Evaluated&lt;TValue&gt;</c> of an <c>Evaluate</c>: it is read with a
/// switch over its cases.
/// </para>
/// <para>
/// Every read is reported: <c>r.Value</c>, <c>r?.Value</c> and a <c>{ Value: ... }</c> property pattern on a union. A <c>nameof</c> is not a read.
/// Fdw.Results and Fdw.Abstractions, where the unions and their members are written, are not reported, nor is the body of a union declared
/// elsewhere.
/// </para>
/// <para>
/// The code fix (<c>UnionValueReadCodeFixProvider</c>, Fdw.CodeFixes) moves only a read on a <c>Result&lt;T&gt;</c> variable that a success check
/// guards, to <c>HasSucceeded(out var value)</c>, by FDW082's fix. Anywhere else what was meant depends on the code around it, and a person
/// writes it: <c>HasSucceeded(out var value)</c> gives the payload of a success; a pattern on the case (<c>r is Success&lt;T&gt; success</c>,
/// <c>r is Failure failure</c>) gives the case's own members. The types are found by their symbols, so the rule needs no compiler that can parse
/// a union.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnionValueReadAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for a read of Value on a result union.
    /// </summary>
    public const string DiagnosticId = "FDW082";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Value read on a result union",
        "'{0}' reads the case {1} holds, not its payload: use HasSucceeded(out var value) for a success's value, or a pattern on the case",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "On Result, Result<T> and Unsuccessful, Value is the union's own member: the case held (Success, None, Failure or Cancelled), not the payload. A read of the payload as r.Value compiles on the union and reads the case. Use HasSucceeded(out var value) for a success's value, or a pattern on the case for its members.");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(StartCompilation);
    }

    private static void StartCompilation(CompilationStartAnalysisContext context)
    {
        if (context.Compilation.AssemblyName is "Fdw.Results" or "Fdw.Abstractions")
            return;

        var unions = ImmutableArray.CreateBuilder<INamedTypeSymbol>();
        foreach (var name in new[] { "Fdw.Results.Result", "Fdw.Results.Result`1", "Fdw.Results.Unsuccessful" })
        {
            if (context.Compilation.GetTypeByMetadataName(name) is { } union)
                unions.Add(union);
        }

        if (unions.Count == 0)
            return;

        var known = unions.ToImmutable();
        context.RegisterOperationAction(read => AnalyzeRead(read, known), OperationKind.PropertyReference);
    }

    private static void AnalyzeRead(OperationAnalysisContext context, ImmutableArray<INamedTypeSymbol> unions)
    {
        var read = (IPropertyReferenceOperation)context.Operation;
        if (!string.Equals(read.Property.Name, "Value", System.StringComparison.Ordinal) ||
            !IsUnion(read.Property.ContainingType, unions) ||
            InTheUnion(context.ContainingSymbol, read.Property.ContainingType) ||
            InNameOf(read))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rule, read.Syntax.GetLocation(), read.Syntax.ToString(), read.Property.ContainingType.Name));
    }

    private static bool IsUnion(INamedTypeSymbol type, ImmutableArray<INamedTypeSymbol> unions)
    {
        foreach (var union in unions)
        {
            if (SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, union))
                return true;
        }

        return UnionOfFailure.Is(type);
    }

    // A union's own members hold the case, so they set and read it.
    private static bool InTheUnion(ISymbol symbol, INamedTypeSymbol union)
    {
        for (var type = symbol.ContainingType; type is not null; type = type.ContainingType)
        {
            if (SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, union.OriginalDefinition))
                return true;
        }

        return false;
    }

    private static bool InNameOf(IOperation operation)
    {
        for (var parent = operation.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is INameOfOperation)
                return true;
        }

        return false;
    }
}

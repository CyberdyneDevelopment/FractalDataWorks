using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Fdw.Analyzers;

/// <summary>
/// FDW089: an asynchronous method takes a CancellationToken. FDW090: a token it takes is used where the body does asynchronous work.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CancellationTokenAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The missing token diagnostic id.</summary>
    public const string MissingDiagnosticId = "FDW089";

    /// <summary>The unused token diagnostic id.</summary>
    public const string UnusedDiagnosticId = "FDW090";

    private static readonly DiagnosticDescriptor MissingRule = new(
        MissingDiagnosticId,
        "An asynchronous method takes a CancellationToken",
        "'{0}' is asynchronous and takes no CancellationToken. Add 'CancellationToken cancellationToken = default', or declare [RunsToCompletion(\"why\")] where stopping halfway leaves a wrong or missing record.",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: false);

    private static readonly DiagnosticDescriptor UnusedRule = new(
        UnusedDiagnosticId,
        "A CancellationToken is honored",
        "'{0}' does asynchronous work and never reads '{1}'. Pass it on, wait with it or check it, or declare [RunsToCompletion(\"why\")] where an interface gives the token and the work must not stop.",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: false);

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [MissingRule, UnusedRule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var types = new CancellationTypes(start.Compilation);
            if (types.Token is null)
                return;

            start.RegisterSymbolAction(symbol => ReportMissing(symbol, types), SymbolKind.Method);
            start.RegisterOperationBlockStartAction(block => WatchToken(block, types));
            start.RegisterOperationBlockStartAction(block => WatchTestToken(block, types));
        });
    }

    private static void ReportMissing(SymbolAnalysisContext context, CancellationTypes types)
    {
        var method = (IMethodSymbol)context.Symbol;
        if (method.MethodKind != MethodKind.Ordinary || method.IsImplicitlyDeclared)
            return;
        if (!method.IsAsync && (!types.IsAsynchronous(method.ReturnType) || CancellationTypes.OnlyAnswersCompletedTasks(method)))
            return;
        if (method.Parameters.Any(p => types.IsToken(p.Type)) || types.SetsSignatureElsewhere(method) || types.IsTestOrStep(method))
            return;

        context.ReportDiagnostic(Diagnostic.Create(MissingRule, method.Locations[0], method.Name));
    }

    // A test or step method cannot declare a token: one that does asynchronous work reads the test context's.
    private static void WatchTestToken(OperationBlockStartAnalysisContext context, CancellationTypes types)
    {
        if (context.OwningSymbol is not IMethodSymbol { MethodKind: MethodKind.Ordinary } method
            || !types.IsTestOrStep(method)
            || (!method.IsAsync && !types.IsAsynchronous(method.ReturnType))
            || method.Parameters.Any(p => types.IsToken(p.Type))
            || types.SetsSignatureElsewhere(method))
            return;

        var read = new ConcurrentQueue<IOperation>();
        var work = new ConcurrentQueue<SyntaxNode>();

        context.RegisterOperationAction(
            operation =>
            {
                if (types.IsTestContextToken(((IPropertyReferenceOperation)operation.Operation).Property))
                    read.Enqueue(operation.Operation);
            },
            OperationKind.PropertyReference);

        context.RegisterOperationAction(
            operation =>
            {
                if (types.StartsWork(operation.Operation))
                    work.Enqueue(operation.Operation.Syntax);
            },
            OperationKind.Await,
            OperationKind.Invocation,
            OperationKind.Loop,
            OperationKind.Using,
            OperationKind.UsingDeclaration);

        context.RegisterOperationBlockEndAction(end =>
        {
            if (read.IsEmpty && !work.IsEmpty)
                end.ReportDiagnostic(Diagnostic.Create(MissingRule, method.Locations[0], method.Name));
        });
    }

    private static void WatchToken(OperationBlockStartAnalysisContext context, CancellationTypes types)
    {
        if (context.OwningSymbol is not IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.ExplicitInterfaceImplementation } method)
            return;

        var token = method.Parameters.FirstOrDefault(p => types.IsToken(p.Type));
        if (token is null || types.StatesWhyItRunsToCompletion(method))
            return;

        var read = new ConcurrentQueue<IParameterSymbol>();
        var work = new ConcurrentQueue<SyntaxNode>();

        context.RegisterOperationAction(
            operation =>
            {
                var parameter = ((IParameterReferenceOperation)operation.Operation).Parameter;
                if (types.IsToken(parameter.Type))
                    read.Enqueue(parameter);
            },
            OperationKind.ParameterReference);

        context.RegisterOperationAction(
            operation =>
            {
                if (types.StartsWork(operation.Operation))
                    work.Enqueue(operation.Operation.Syntax);
            },
            OperationKind.Await,
            OperationKind.Invocation,
            OperationKind.Loop,
            OperationKind.Using,
            OperationKind.UsingDeclaration);

        context.RegisterOperationBlockEndAction(end =>
        {
            if (read.IsEmpty && !work.IsEmpty)
                end.ReportDiagnostic(Diagnostic.Create(UnusedRule, token.Locations[0], method.Name, token.Name));
        });
    }
}

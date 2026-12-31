using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// FDW064 (FDW-5476): a result that a method receives from a call, and that failed, is dealt with: returned, passed up through
/// <c>PassUp</c>, <c>WithoutValue</c>, <c>Caused</c>, <c>Chain</c> or <c>WithDetails</c>, handed to ResultTypes, handed whole to something that takes a
/// result, or ended with <c>LogAndEnd</c> (<see cref="ReceivedFailureDealing"/>). Two things are reported: a received
/// result whose failure branch does none of these (a bare check of <c>IsSuccess</c>, or a new failure that drops the cause), and a
/// dispatch through ResultTypes of a result that can carry a code no option of the collection handles.
/// </summary>
/// <remarks>
/// <para>
/// A received result is a local declared from a call that returns a result, <c>var r = await service.Execute(ct);</c>. Its failure
/// branches are the branches of an <c>if</c>, and the arms of a conditional expression, that a failure of <c>r</c> can enter: the
/// then-branch of <c>!r.IsSuccess</c>, and of <c>!r.HasSucceeded(out var v) || v is null</c> as well (<see cref="FailurePaths"/>, FDW-10742); each
/// must hold a deal with <c>r</c>. When there is no such branch
/// (a guard that returns on success, a <c>return</c> after the check), the method must hold a deal with <c>r</c> somewhere that is not
/// known to be a success. The match is by the text of the expression and the checks are the ones <see cref="ResultGuards"/> makes for
/// FDW057; the rule follows no data flow.
/// </para>
/// <para>
/// The coverage check reads the callee's declared list and the <c>[ResultCodeOption]</c> and <c>[ResultBandOption]</c> attributes of the
/// options the compilation can see; success codes (below 20000) need no option. It is made only where a list is declared.
/// </para>
/// <para>
/// A received cancel (FDW-6062) asks nothing more of this rule: a cancel is not a failure, a branch that tests <c>IsCancelled</c> is not a failure
/// branch, and every deal above keeps a cancel a cancel (<c>PassUp</c>, <c>WithoutValue</c>, <c>Caused</c> and <c>WithDetails</c> copy the status, <c>Chain</c>
/// keeps an inner cancel cancelled, and <c>ResultTypes.ByCode(r.ResultCode())</c> reaches the option that passes it up). A check that
/// lets a cancel through to a failure branch's dispatch by <c>FailureResultCode()</c>, or past a failure check, is FDW070's to report.
/// </para>
/// <para>
/// The rule ships disabled. A domain switches it on, as the enforcement, in <c>public/.editorconfig</c> with
/// <c>dotnet_diagnostic.FDW064.severity = error</c>, after its declarations (FDW065, FDW066) are on.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ReceivedFailureNotDealtWithAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for a received failure that is not dealt with.
    /// </summary>
    public const string DiagnosticId = "FDW064";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "A received failure is dealt with",
        "{0}",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: false,
        description: "A result received from a call that failed is returned, passed up through PassUp, WithoutValue, Caused, Chain or WithDetails, handed to ResultTypes, handed whole to something that takes a result, or ended with LogAndEnd. A bare check of IsSuccess does not deal with it, and neither does a new failure that drops the cause. A code the callee declares needs an option in the ResultTypes collection it is dispatched through.");

    private static readonly (ImmutableDictionary<string, string?> Properties, ImmutableArray<Location> Targets) NoFix =
        (ImmutableDictionary<string, string?>.Empty, ImmutableArray<Location>.Empty);

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(compilationContext =>
        {
            var symbols = ResultCodeSymbols.For(compilationContext.Compilation);
            if (!symbols.KnowsResults)
            {
                return;
            }

            compilationContext.RegisterSyntaxNodeAction(nodeContext => AnalyzeBlock(nodeContext, symbols), SyntaxKind.Block);
            compilationContext.RegisterSyntaxNodeAction(nodeContext => AnalyzeDispatch(nodeContext, symbols), SyntaxKind.InvocationExpression);
        });
    }

    // Why the block and not the declaration: a diagnostic is local, so a code fix may be registered for it, only when its location is inside
    // the node the action analyzes. The failure branches this rule reports come after the declaration that receives the result, so the
    // action runs on the block that holds both, and every report is inside it.
    private static void AnalyzeBlock(SyntaxNodeAnalysisContext context, ResultCodeSymbols symbols)
    {
        var block = (BlockSyntax)context.Node;
        foreach (var statement in block.Statements)
        {
            if (statement is LocalDeclarationStatementSyntax declaration)
            {
                AnalyzeReceived(context, symbols, declaration, block);
            }
        }
    }

    private static void AnalyzeReceived(SyntaxNodeAnalysisContext context, ResultCodeSymbols symbols, LocalDeclarationStatementSyntax declaration, BlockSyntax block)
    {
        if (declaration.Declaration.Variables.Count != 1 ||
            declaration.Declaration.Variables[0] is not { Initializer: { } initializer } variable ||
            string.Equals(variable.Identifier.ValueText, "_", System.StringComparison.Ordinal) ||
            !ReceivesResult(initializer.Value, context.SemanticModel, symbols, context.CancellationToken))
        {
            return;
        }

        var key = variable.Identifier.ValueText;
        var following = new List<SyntaxNode>();
        var seen = false;
        foreach (var statement in block.Statements)
        {
            if (seen)
            {
                following.Add(statement);
            }
            else if (ReferenceEquals(statement, declaration))
            {
                seen = true;
            }
        }

        var regions = FailureRegions(following, key, block);
        if (regions.Count == 0)
        {
            if (!ReceivedFailureDealing.HoldsDeal(following, key, context.SemanticModel, symbols, context.CancellationToken))
            {
                Report(
                    context,
                    variable.Identifier.GetLocation(),
                    "The failure of '" + key + "' is never dealt with: return it, pass it up through PassUp, WithoutValue, Caused, Chain or WithDetails, hand it whole to what takes a result, or end it with LogAndEnd",
                    FixFacts(context, symbols, initializer.Value, key, ResultCodeProperties.Tail, TailTarget(following, key)));
            }

            return;
        }

        foreach (var (region, location, kind) in regions)
        {
            if (!ReceivedFailureDealing.Deals(region, key, block, context.SemanticModel, symbols, context.CancellationToken))
            {
                Report(
                    context,
                    location,
                    "This failure branch of '" + key + "' does not deal with it: a bare check of IsSuccess, or a new failure that drops the cause, does not count; return it, pass it up through PassUp, WithoutValue, Caused, Chain or WithDetails, hand it whole to what takes a result, or end it with LogAndEnd",
                    kind is null ? NoFix : FixFacts(context, symbols, initializer.Value, key, kind, ReturnTarget(region)));
            }
        }
    }

    private static void AnalyzeDispatch(SyntaxNodeAnalysisContext context, ResultCodeSymbols symbols)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (symbols.ResultType is null ||
            context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol method ||
            !symbols.IsProcess(method) ||
            !symbols.Options.Exists ||
            invocation.ArgumentList.Arguments.Count == 0 ||
            new ResultReturnCodes(context.SemanticModel, symbols, context.CancellationToken).Of(invocation.ArgumentList.Arguments[0].Expression) is not { } carried)
        {
            return;
        }

        var unhandled = symbols.Options.Coverage.Missing(carried.From(ResultCodeSymbols.FirstFailureNumber));
        if (!unhandled.IsEmpty)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                invocation.GetLocation(),
                ImmutableDictionary<string, string?>.Empty.Add(ResultCodeProperties.Unhandled, unhandled.ToText()),
                "The result handed to ResultTypes can carry " + unhandled + ", for which the collection has no option: add an option that handles it"));
        }
    }

    private static bool ReceivesResult(ExpressionSyntax value, SemanticModel model, ResultCodeSymbols symbols, System.Threading.CancellationToken cancellationToken)
    {
        var current = value;
        while (true)
        {
            switch (current)
            {
                case AwaitExpressionSyntax awaited:
                    current = awaited.Expression;
                    continue;
                case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" } configured }:
                    current = configured.Expression;
                    continue;
                case InvocationExpressionSyntax call:
                    return model.GetSymbolInfo(call, cancellationToken).Symbol is IMethodSymbol method &&
                           symbols.IsUnion(method.ReturnType);
                default:
                    return false;
            }
        }
    }

    // Why these four: they are the places a check of the result puts code for a failure. Each is a region that must deal with it.
    private static List<(SyntaxNode Region, Location Location, string? Kind)> FailureRegions(List<SyntaxNode> scope, string key, BlockSyntax block)
    {
        var regions = new List<(SyntaxNode Region, Location Location, string? Kind)>();
        foreach (var node in scope.SelectMany(ResultDealing.Walk))
        {
            switch (node)
            {
                case IfStatementSyntax check:
                    AddRegion(regions, check.Statement, check.Condition, whenTrue: true, check.IfKeyword, ResultCodeProperties.Then, key, block);
                    AddRegion(regions, check.Else?.Statement, check.Condition, whenTrue: false, check.IfKeyword, ResultCodeProperties.Else, key, block);
                    break;
                case ConditionalExpressionSyntax choice:
                    AddRegion(regions, choice.WhenTrue, choice.Condition, whenTrue: true, choice, ResultCodeProperties.Arm, key, block);
                    AddRegion(regions, choice.WhenFalse, choice.Condition, whenTrue: false, choice, ResultCodeProperties.Arm, key, block);
                    break;
            }
        }

        return regions;
    }

    // Why no kind for a branch that a success can enter too: the fix hands the result to the dispatch, which takes a failure only.
    private static void AddRegion(
        List<(SyntaxNode Region, Location Location, string? Kind)> regions,
        SyntaxNode? region,
        ExpressionSyntax condition,
        bool whenTrue,
        SyntaxNodeOrToken reported,
        string kind,
        string key,
        BlockSyntax block)
    {
        if (region is null)
        {
            return;
        }

        var proves = whenTrue
            ? ResultGuards.ProvesWhenTrue(condition, key, success: false)
            : ResultGuards.ProvesWhenFalse(condition, key, success: false);
        if ((proves || FailurePaths.Enters(condition, key, whenTrue, block)) && reported.GetLocation() is { } location)
        {
            regions.Add((region, location, proves ? kind : null));
        }
    }

    private static void Report(
        SyntaxNodeAnalysisContext context,
        Location location,
        string message,
        (ImmutableDictionary<string, string?> Properties, ImmutableArray<Location> Targets) facts) =>
        context.ReportDiagnostic(Diagnostic.Create(Rule, location, facts.Targets, facts.Properties, message));

    // Why the facts are worked out here: the fix has the diagnostic and the document, and what a dispatch carries comes from symbols of
    // other assemblies. Nothing is stated when a part cannot be worked out, so the fix offers only what it can write without guessing.
    private static (ImmutableDictionary<string, string?> Properties, ImmutableArray<Location> Targets) FixFacts(
        SyntaxNodeAnalysisContext context,
        ResultCodeSymbols symbols,
        ExpressionSyntax received,
        string key,
        string kind,
        ExpressionSyntax? target)
    {
        if (target is null ||
            !symbols.CanDispatch ||
            ResultDealing.EnclosingMethod(received) is not { } declaration ||
            context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not { } method ||
            !(method.IsAsync || SymbolEqualityComparer.Default.Equals(symbols.Unwrap(method.ReturnType), method.ReturnType)))
        {
            // Why not a Task that is not awaited: the dispatch is a result, and the method hands back a Task of one.
            return NoFix;
        }

        var properties = ImmutableDictionary<string, string?>.Empty
            .Add(ResultCodeProperties.Received, key)
            .Add(ResultCodeProperties.Region, kind)
            .Add(ResultCodeProperties.ResultArgument, ResultArgument(method, symbols, context.SemanticModel, target.SpanStart));

        if (HasContextMessage(context, symbols, target))
        {
            properties = properties.Add(ResultCodeProperties.ContextMessage, "true");
        }

        // Process takes a Result, so a received Result<T> is handed over as WithoutValue() (FDW-8863); written as it is, the fix did not compile.
        if (context.SemanticModel.GetTypeInfo(received, context.CancellationToken).Type is INamedTypeSymbol { Arity: 1 } receivedType && symbols.IsUnion(receivedType))
        {
            properties = properties.Add(ResultCodeProperties.ReceivedHasValue, "true");
        }

        if (Dispatch(context, symbols, received) is { } dispatch)
        {
            properties = properties.Add(ResultCodeProperties.Dispatch, dispatch.ToText());
            if (DeclaredResultCodes.Of(method, symbols) is { } own)
            {
                properties = properties.Add(ResultCodeProperties.Missing, own.Missing(dispatch).ToText());
            }
        }

        return (properties, ImmutableArray.Create(target.GetLocation()));
    }

    // Why a message of its own: a failure branch that logs and returns Failure.From(message) states what the caller adds, and the dispatch
    // keeps it as the context message, so the caller's message still reaches the result. It is converted to the method's union or handed to the union's case constructor (new Result<T>(Failure.From(message))).
    private static bool HasContextMessage(SyntaxNodeAnalysisContext context, ResultCodeSymbols symbols, ExpressionSyntax target) =>
        CaseOf(context, symbols, target) is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "From" }, ArgumentList.Arguments: { Count: 1 } arguments } made &&
        symbols.Message is not null &&
        context.SemanticModel.GetSymbolInfo(made, context.CancellationToken).Symbol is IMethodSymbol failure &&
        symbols.IsUnionFailureFactory(failure) &&
        context.SemanticModel.GetTypeInfo(arguments[0].Expression, context.CancellationToken).Type is { } type &&
        ResultCodeSymbols.Implements(type, symbols.Message);

    // The case a union's constructor is handed (new Result<T>(Failure.From(message))); the expression itself otherwise.
    private static ExpressionSyntax CaseOf(SyntaxNodeAnalysisContext context, ResultCodeSymbols symbols, ExpressionSyntax target) =>
        target is BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: { Count: 1 } created } &&
        symbols.IsUnion(context.SemanticModel.GetTypeInfo(target, context.CancellationToken).Type)
            ? created[0].Expression
            : target;

    // Why the interface member's list: a dispatch hides which option runs, so it carries what Process declares, and the codes of the
    // result handed to it where the member is marked as handing back what it received.
    private static ResultCodeSet? Dispatch(SyntaxNodeAnalysisContext context, ResultCodeSymbols symbols, ExpressionSyntax received)
    {
        if (symbols.ProcessMember is not { } process || DeclaredResultCodes.Own(process, symbols) is not { } declared)
        {
            return null;
        }

        if (DeclaredResultCodes.NamedParameters(process, symbols).Count == 0)
        {
            return declared;
        }

        return new ResultReturnCodes(context.SemanticModel, symbols, context.CancellationToken).Of(received) is { } carried
            ? declared.Union(carried)
            : null;
    }

    private static string ResultArgument(IMethodSymbol method, ResultCodeSymbols symbols, SemanticModel model, int position) =>
        symbols.Unwrap(method.ReturnType) is INamedTypeSymbol { Arity: 1 } generic &&
        symbols.IsUnion(generic)
            ? generic.TypeArguments[0].ToMinimalDisplayString(model, position)
            : "object";

    // Why the last return: a failure branch that logs and then returns the caller's own failure ends in that return, and the dispatch
    // takes its place. A branch that does not end in a return has nothing to replace, and no fix is offered for it.
    private static ExpressionSyntax? ReturnTarget(SyntaxNode region)
    {
        switch (region)
        {
            case ReturnStatementSyntax { Expression: { } returned }:
                return returned;
            case BlockSyntax block:
                return block.Statements.LastOrDefault() is ReturnStatementSyntax { Expression: { } last } ? last : null;
            case ExpressionSyntax arm:
                return arm;
            default:
                return null;
        }
    }

    // Why the first return after the guard: `if (r.IsSuccess) { ...return; }` followed by the failure return is the one shape of
    // "never dealt with" whose failure path is a single statement the fix can replace.
    private static ExpressionSyntax? TailTarget(List<SyntaxNode> following, string key)
    {
        for (var index = 0; index < following.Count; index++)
        {
            if (following[index] is not IfStatementSyntax { Else: null } guard ||
                !ResultGuards.ProvesWhenFalse(guard.Condition, key, success: false) ||
                !ResultGuards.EndsInExit(guard.Statement))
            {
                continue;
            }

            for (var next = index + 1; next < following.Count; next++)
            {
                if (following[next] is ReturnStatementSyntax { Expression: { } returned })
                {
                    return returned;
                }
            }

            return null;
        }

        return null;
    }
}

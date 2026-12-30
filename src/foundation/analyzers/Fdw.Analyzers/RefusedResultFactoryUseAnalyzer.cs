using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// FDW069 (FDW-6062): a result factory is used in a way Fdw.Results refuses. At run time such a use answers a named failure in
/// place of the result asked for; this rule reports it where it is written.
/// </summary>
/// <remarks>
/// <para>Reported, each only for a number the rule can follow (<see cref="ResultNumbers"/>):</para>
/// <list type="bullet">
/// <item><description><c>Failure</c> or <c>Chain</c> with a code or message numbered below 20000: a failed result is built from a failure number, and band 1 holds successes and the cancelled code. This is also the guard the renumbering asked for (FDW-5820).</description></item>
/// <item><description><c>Success</c> with the cancelled code 10010: a cancel is built with <c>Cancelled</c>.</description></item>
/// <item><description><c>Cancelled</c> with a code that is not 10010: a failure is built with <c>Failure</c>.</description></item>
/// </list>
/// <para>
/// A code or message held in a parameter, a field or a property is not judged: its number is the caller's, and a guess at it would be a
/// fallback. Why the return-code reader can count <c>Success</c> and <c>Cancelled</c> as carrying no failure code: a use this rule passes
/// never takes the refusing path.
/// </para>
/// <para>
/// The rule ships disabled, like FDW064 to FDW067. A domain switches it on in <c>public/.editorconfig</c> with
/// <c>dotnet_diagnostic.FDW069.severity = error</c> once its cancel producers return <c>Cancelled</c> (FDW-6064 to FDW-6066); since FDW-6067 it is
/// an error in every section where FDW070 is. Fdw.Results refuses the same uses at run time: <c>FailureGivenNonFailureNumber</c>,
/// <c>SuccessGivenCancelledCode</c> and <c>CancelledWithWrongCode</c>.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RefusedResultFactoryUseAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for a factory use Fdw.Results refuses.
    /// </summary>
    public const string DiagnosticId = "FDW069";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "A result factory is used in a way Fdw.Results refuses",
        "{0}",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: false,
        description: "Failure and Chain take a failure number (20000 or more); Success does not take the cancelled code 10010; Cancelled takes only 10010. Each refused use answers a named failure at run time in place of the result asked for.");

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
            if (symbols.ResultCode is null)
            {
                return;
            }

            compilationContext.RegisterSyntaxNodeAction(nodeContext => Analyze(nodeContext, symbols), SyntaxKind.InvocationExpression);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, ResultCodeSymbols symbols)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol method ||
            FactoryKind(method, symbols) is not { } kind)
        {
            return;
        }

        var refusal = kind switch
        {
            "Failure" => BelowFailureNumbers(invocation, context, symbols, messagesToo: true),
            "Chain" => BelowFailureNumbers(invocation, context, symbols, messagesToo: false),
            "Success" => CodeArgument(invocation, context, symbols) is ResultCodeSymbols.CancelledNumber
                ? "Success is given the cancelled code " + Text(ResultCodeSymbols.CancelledNumber) + ", which Fdw.Results refuses: build a cancel with Cancelled"
                : null,
            "Cancelled" => CodeArgument(invocation, context, symbols) is { } number && number != ResultCodeSymbols.CancelledNumber
                ? "Cancelled is given the code " + Text(number) + ", and Fdw.Results takes only the cancelled code " + Text(ResultCodeSymbols.CancelledNumber) + ": build a failure with Failure"
                : null,
            _ => null,
        };

        if (refusal is not null)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation(), refusal));
        }
    }

    // Which factory a call is, by the kind the checks above use: Failure.From and a result's Chain take a failure number; Succeeded and NoValue
    // take no cancelled code; Cancelled.From takes no other. Each refused use answers a failure at run time (SuccessRefusals).
    private static string? FactoryKind(IMethodSymbol method, ResultCodeSymbols symbols) =>
        symbols.IsUnionFailureFactory(method) ? "Failure"
        : symbols.IsUnionSuccessFactory(method) ? "Success"
        : symbols.IsUnionCancelFactory(method) ? "Cancelled"
        : method is { IsStatic: false, Name: "Chain" } && symbols.IsUnion(method.ContainingType) ? "Chain"
        : null;

    // Why the code argument decides when there is one: Failure(code, ...) and Chain(code, inner, ...) make one message that carries the
    // code's number. A failure of messages carries each message's number.
    private static string? BelowFailureNumbers(InvocationExpressionSyntax invocation, SyntaxNodeAnalysisContext context, ResultCodeSymbols symbols, bool messagesToo)
    {
        if (CodeArgument(invocation, context, symbols) is { } code)
        {
            return code < ResultCodeSymbols.FirstFailureNumber ? BelowText(code, "code") : null;
        }

        if (!messagesToo || symbols.Message is null)
        {
            return null;
        }

        foreach (var argument in invocation.ArgumentList.Arguments)
        {
            if (context.SemanticModel.GetTypeInfo(argument.Expression, context.CancellationToken).Type is { } type &&
                ResultCodeSymbols.Implements(type, symbols.Message) &&
                ResultNumbers.OfMessage(argument.Expression, context.SemanticModel, symbols, context.CancellationToken) is { } number &&
                number < ResultCodeSymbols.FirstFailureNumber)
            {
                return BelowText(number, "message");
            }
        }

        return null;
    }

    // Why the first argument that is a result code: Success(code, details), Success(value, code, details), Failure(code, ...), Chain(code, ...)
    // and Cancelled(code, details) each take one.
    private static int? CodeArgument(InvocationExpressionSyntax invocation, SyntaxNodeAnalysisContext context, ResultCodeSymbols symbols)
    {
        foreach (var argument in invocation.ArgumentList.Arguments)
        {
            if (symbols.ResultCode is { } codeType &&
                context.SemanticModel.GetTypeInfo(argument.Expression, context.CancellationToken).Type is { } type &&
                ResultCodeSymbols.Implements(type, codeType))
            {
                return ResultNumbers.OfCode(argument.Expression, context.SemanticModel, context.CancellationToken);
            }
        }

        return null;
    }

    private static string BelowText(int number, string kind) =>
        "A failed result is built from a " + kind + " numbered " + Text(number) + ", below the failure numbers (" + Text(ResultCodeSymbols.FirstFailureNumber) +
        " and more), which Fdw.Results refuses: a cancel is built with Cancelled, a success with Success, a failure from a failure number";

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}

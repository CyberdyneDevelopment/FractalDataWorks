using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Fdw.Analyzers;

/// <summary>
/// FDW079 (FDW-8211): a success given a value that may be null. A <c>Result&lt;T&gt;</c> of Fdw.Results that succeeded always has a value, and
/// <c>Succeeded</c> answers the failure MissingValue when it is given null. A value that is deliberately absent is a None, made with
/// <c>Result&lt;T&gt;.NoValue</c> (FDW-8436).
/// </summary>
/// <remarks>
/// <para>
/// The value given to any <c>Result&lt;T&gt;.Succeeded</c> overload is reported when it is the null literal, a <c>default</c> of a type that can
/// hold null (a reference type, a nullable value type, or a type parameter not constrained to a value type), or an expression that the
/// compiler's nullable analysis says may be null at that point. That analysis follows the checks made before it, so a value checked for null
/// first is not reported.
/// </para>
/// <para>
/// Why a value that says it is absent is reported even when it is forced with <c>!</c> (FDW-8212): 1.x wrote "found nothing" as
/// <c>Succeeded(default!)</c>, <c>Succeeded(found ? row : default!)</c> and <c>Succeeded(rows.FirstOrDefault(...)!)</c>, and in 2.0 each answers
/// MissingValue where a None was meant. The r728 test round found it in DomainConfigurationProviderBase's reads of a row that does not exist and
/// in the configuration doubles of the tests. So a null literal, a <c>default</c> of a type that can hold null, a call whose name ends in
/// <c>OrDefault</c> and is not given the value to answer, and a conditional with such a branch are reported, through any <c>!</c>.
/// </para>
/// <para>
/// Not seen: a variable in code where nullable analysis is off. A variable forced with <c>!</c> is read under the <c>!</c> (FDW-8862): it is
/// reported where the flow analysis says it may be null there, and not where the code proved it holds a value.
/// </para>
/// <para>
/// An error by default, as FDW078 is: the unions are new, and no product code calls <c>Succeeded</c> yet. There is no code fix in this rule: the
/// rewrite to <c>NoValue</c> belongs to the fix that moves code to the unions (FDW-8212). The type is found by its symbol, so the rule needs no
/// compiler that can parse a union.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NullSuccessValueAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for a success given a value that may be null.
    /// </summary>
    public const string DiagnosticId = "FDW079";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "A success is given a value that may be null",
        "'{0}' may be null here, and a success always has a value: use NoValue where there may be none, or check for null first",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Result<T>.Succeeded answers the failure MissingValue when it is given null, because a success always has a value. A value that is deliberately absent is a None: return Result<T>.NoValue, or check the value for null and return NoValue when it is.");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(Analyze, OperationKind.Invocation);
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var invocation = (IInvocationOperation)context.Operation;
        if (!IsSucceeded(invocation.TargetMethod))
            return;

        // The value is the parameter of type T; the others are messages, a code or a status.
        var value = invocation.Arguments.FirstOrDefault(argument => argument.Parameter is { OriginalDefinition.Type: ITypeParameterSymbol });
        if (value is null)
            return;

        // The argument's own expression, so a `!`, which makes no operation of its own, is inside the span reported. Why the nearest argument of
        // this call and not value.Syntax: for `default!` the bound tree drops the suppression, and the argument operation's syntax is the bare
        // `default` literal, whose parent is the `!`, not the argument (r731).
        var given = value.Syntax.FirstAncestorOrSelf<ArgumentSyntax>() is { } argument && argument.Parent?.Parent == invocation.Syntax
            ? argument.Expression
            : value.Value.Syntax;
        if (!MayBeNull(value.Value, given, context.CancellationToken))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, given.GetLocation(), given.ToString()));
    }

    private static bool IsSucceeded(IMethodSymbol method) =>
        method is { Name: "Succeeded", IsStatic: true, ContainingType: { Name: "Result", Arity: 1, TypeKind: TypeKind.Struct, ContainingType: null } type }
        && type.ContainingNamespace is { Name: "Results", ContainingNamespace: { Name: "Fdw", ContainingNamespace.IsGlobalNamespace: true } };

    // A value that says it is absent is null wherever it is, forced or not. Anything else is null where the flow analysis says so, read on the
    // expression under any `!` (FDW-8862): the `!` itself is always NotNull, so `Succeeded(snapshot!)` after a read that can answer null was
    // never seen. A value the code proved is there is NotNull by flow under its `!` too, so a `!` that states real knowledge is not reported.
    // Why the forced expression is bound again on the side: the compiler makes no node of its own for a `!`, it marks the operand suppressed,
    // so GetTypeInfo of the operand answers the suppressed NotNull too (r776). A speculative binding of the bare expression at the same place
    // reads the flow state the method had there, before the `!`.
    private static bool MayBeNull(IOperation value, SyntaxNode given, CancellationToken cancellationToken)
    {
        if (Absent(value))
            return true;

        if (value.SemanticModel is not { } model)
            return false;

        var forced = Forced(given);
        return (ReferenceEquals(forced, given)
            ? model.GetTypeInfo(given, cancellationToken).Nullability.FlowState
            : model.GetSpeculativeTypeInfo(forced.SpanStart, SyntaxFactory.ParseExpression(forced.ToString()), SpeculativeBindingOption.BindAsExpression)
                .Nullability.FlowState) == NullableFlowState.MaybeNull;
    }

    // The expression a `!` (or several, or parentheses around one) is written on.
    private static SyntaxNode Forced(SyntaxNode given)
    {
        var forced = given;
        while (true)
        {
            if (forced is PostfixUnaryExpressionSyntax postfix && postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression))
                forced = postfix.Operand;
            else if (forced is ParenthesizedExpressionSyntax parenthesized)
                forced = parenthesized.Expression;
            else
                return forced;
        }
    }

    // The null literal, a default of a type that can hold null, an OrDefault call that is not given the value to answer, and a conditional with
    // such a branch. A `!` makes no operation of its own, so it is looked through.
    private static bool Absent(IOperation value)
    {
        var given = value;
        while (given is IConversionOperation { IsImplicit: true } conversion)
            given = conversion.Operand;

        return given switch
        {
            { ConstantValue: { HasValue: true, Value: null } } => true,
            IDefaultValueOperation { Type: { } type } => CanHoldNull(type),
            IConditionalOperation { WhenFalse: { } whenFalse } conditional => Absent(conditional.WhenTrue) || Absent(whenFalse),
            IInvocationOperation { TargetMethod: { } method } => method.Name.EndsWith("OrDefault", System.StringComparison.Ordinal)
                && !method.Parameters.Any(parameter => string.Equals(parameter.Name, "defaultValue", System.StringComparison.Ordinal))
                && CanHoldNull(method.ReturnType),
            _ => false,
        };
    }

    private static bool CanHoldNull(ITypeSymbol type) =>
        type.IsReferenceType
        || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
        || type is ITypeParameterSymbol { HasValueTypeConstraint: false, HasUnmanagedTypeConstraint: false };
}

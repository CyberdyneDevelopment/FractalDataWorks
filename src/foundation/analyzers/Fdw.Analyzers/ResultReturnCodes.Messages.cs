using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.Analyzers;

/// <summary>
/// The part of the reading that follows the message inside a <c>Failure</c>, and the returns of a method that makes a message with no number
/// of its own (FDW-6005).
/// </summary>
/// <remarks>
/// <para>
/// A message carries the number its maker states: the EventId of a message-logging method, or the <c>public const int ResultCode</c> of the
/// type of a static method. A method that makes a message with no number of its own picks one of the messages it calls (a check that names
/// the first thing wrong, or a reader such as <c>NoValueReason</c> that gives the reason of a result). Its codes are the list it declares on
/// itself, united with what each argument it names in <c>[ReturnsCodesOfArgument]</c> carries, as for a member that returns a result.
/// FDW065 holds its returns inside that list, and FDW066 reports it when it declares none, so the fix writes the list.
/// </para>
/// <para>
/// Why a set and not one number: such a method returns one of several messages, so a failure built from its message can carry any of them.
/// </para>
/// </remarks>
internal sealed partial class ResultReturnCodes
{
    /// <summary>
    /// The failure codes a return of <paramref name="method"/> can carry: read as a message when the method makes a message with no number of
    /// its own (a <see langword="null"/> return is no message and carries nothing), and as a result otherwise. <see langword="null"/> when
    /// they are not known.
    /// </summary>
    public ResultCodeSet? OfReturn(ExpressionSyntax expression, IMethodSymbol method) =>
        _symbols.IsMessageHelper(method) ? MessageCodesOf(expression, 0) : Of(expression);

    // Why a null is nothing: a check returns null when nothing is wrong, and a caller builds a failure only from a message it was given.
    // Why a local is followed only when assigned once: with two assignments the message is one of two, and a result code stated for
    // one of them would be a guess. A parameter is not followed, because its value is the caller's.
    private ResultCodeSet? MessageCodesOf(ExpressionSyntax expression, int depth)
    {
        if (depth > MaxDepth)
        {
            return Unknown("returns Failure of a message built through more than " + MaxDepth.ToString(CultureInfo.InvariantCulture) + " steps");
        }

        switch (expression)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                return MessageCodesOf(parenthesized.Expression, depth);
            case PostfixUnaryExpressionSyntax suppressed when suppressed.IsKind(SyntaxKind.SuppressNullableWarningExpression):
                return MessageCodesOf(suppressed.Operand, depth);
            case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.NullLiteralExpression):
                return ResultCodeSet.Empty;
            case ConditionalExpressionSyntax conditional:
                return Join(MessageCodesOf(conditional.WhenTrue, depth + 1), MessageCodesOf(conditional.WhenFalse, depth + 1));
            case InvocationExpressionSyntax call:
                return _model.GetSymbolInfo(call, _cancellationToken).Symbol is IMethodSymbol made
                    ? MessageCodesOfCall(call, made, depth)
                    : Unknown("returns Failure of a call that does not resolve to a method");
            case IdentifierNameSyntax identifier:
                return LocalMessageCodes(identifier, depth);
            default:
                return Unknown("returns Failure of an expression that is not a call to a message (" + expression.Kind() + ")");
        }
    }

    private ResultCodeSet? MessageCodesOfCall(InvocationExpressionSyntax call, IMethodSymbol made, int depth)
    {
        if (_symbols.MessageCode(made) is { } code)
        {
            Messages?.Add((code, Named(made)));
            return ResultCodeSet.Of(code, code);
        }

        if (_symbols.MessageNumber(made) is { } below && below < ResultCodeSymbols.FirstFailureNumber)
        {
            var reason = "returns Failure of the message made by " + Named(made) + ", numbered " + below.ToString(CultureInfo.InvariantCulture) + ", which is below the failure numbers (" +
                         ResultCodeSymbols.FirstFailureNumber.ToString(CultureInfo.InvariantCulture) + " and more)";
            BelowFailureBands?.Add(reason);
            return Unknown(reason);
        }

        if (_symbols.IsMessageHelper(made) && (DeclaredMessage(made) ?? Provisional(made)) is { } declared)
        {
            return WithArguments(call, made, declared, depth);
        }

        // Why the assembly: a method that picks a message and declares no list is one more member a run must write first, as a callee that
        // returns a result is (FDW-5671).
        if (_symbols.IsMessageHelper(made) && made.ContainingAssembly is { } assembly)
        {
            _blockerAssemblies?.Add(assembly.Name);
        }

        return Unknown("returns Failure of the message made by " + Named(made) + ", which states no failure number");
    }

    private ResultCodeSet? LocalMessageCodes(IdentifierNameSyntax identifier, int depth)
    {
        var symbol = _model.GetSymbolInfo(identifier, _cancellationToken).Symbol;

        // Why a named message parameter adds nothing: the declaration says the member returns the codes of the message its caller hands there,
        // so they are read where the caller is (FDW-6170).
        if (symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol owner } parameter && _symbols.IsMessage(parameter.Type) && Forwards(owner, parameter))
        {
            return ResultCodeSet.Empty;
        }

        if (symbol is not ILocalSymbol local)
        {
            return Unknown("returns Failure of the " + KindOf(symbol) + " '" + identifier.Identifier.ValueText + "', whose message is not followed");
        }

        var values = Assigned(local, identifier).ToList();
        return values.Count == 1
            ? MessageCodesOf(values[0], depth + 1)
            : Unknown("returns Failure of the local '" + local.Name + "', which is assigned " + values.Count.ToString(CultureInfo.InvariantCulture) + " times (only a single assignment is followed)");
    }

    // Why the definition the call is reduced from: an extension method such as NoValueReason is called in its reduced form, and the list is
    // written on the static method.
#if FDW_FIX
    private ResultCodeSet? DeclaredMessage(IMethodSymbol method) =>
        Superseded?.Invoke(method.OriginalDefinition) == true ? null : DeclaredResultCodes.Of((method.ReducedFrom ?? method).OriginalDefinition, _symbols);
#else
    private ResultCodeSet? DeclaredMessage(IMethodSymbol method) => DeclaredResultCodes.Of((method.ReducedFrom ?? method).OriginalDefinition, _symbols);
#endif
}

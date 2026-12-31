using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.Analyzers;

/// <summary>
/// Reads a helper's body to say what it answers when a result it is handed is a cancel (FDW-7870), for FDW074 and FDW075.
/// </summary>
/// <remarks>
/// <para>
/// Why: a cancel handed to a helper that builds a new failure or success from it is lost there, and the call site shows nothing (GraphDataSetRunner's
/// RunFailed, UiFeedbackStore.Failed&lt;T&gt;, found by hand in FDW-7831). A helper that only hands it back passes the cancel up, as a member that
/// states <c>[ReturnsCodesOfArgument]</c> does.
/// </para>
/// <para>
/// What is read, cheapest first (r332 cost a 45% slower compile when every call was read):
/// <list type="bullet">
/// <item><description>Only a result held in a variable is a received result: an argument (or an extension's receiver) that is a name or a member
/// access of names. A result made right there in the argument list, <c>Noted(problems, GraphRefusal.Of(..))</c>, is not (r332).</description></item>
/// <item><description>The cancel of that variable must reach the call.</description></item>
/// <item><description>The callee must return a result and be declared in the same file: reading another file needs its semantic model, which an
/// analyzer may not ask the compilation for (RS1030).</description></item>
/// <item><description>Its answer is worked out once per method and parameter in a compilation.</description></item>
/// </list>
/// </para>
/// <para>
/// Each return of the helper is taken apart into the results it can be (the arms of a conditional, through await, ConfigureAwait and
/// Task.FromResult), and only those a cancel of the parameter reaches count (<see cref="ResultStateGuards.At"/>, with the model). A new Failure
/// behind the code's own stop is not a cancel rebuilt (as CancelReaching reads it), a new Success that carries the parameter in its value reports
/// on it rather than dropping it, and a Chain over any received result is the code's choice of which result answers (r332). Anything the reading
/// does not know is <see cref="HandedCancelAnswer.Unknown"/>, and the call is read as it was before. Nothing is assumed.
/// </para>
/// </remarks>
internal static class HandedCancel
{
    // Why a limit: a helper may hand the result to another helper, and one may hand it to itself.
    private const int Depth = 3;

    private static readonly ConditionalWeakTable<Compilation, ConcurrentDictionary<(IMethodSymbol Method, string Parameter), HandedCancelAnswer>> Answered = new();

    private static readonly ConditionalWeakTable<SyntaxTree, HashSet<string>> ResultMethodNames = new();

    /// <summary>
    /// The variable handed to <paramref name="call"/> whose cancel reaches the call and that the helper rebuilds, with how it rebuilds it;
    /// <see langword="null"/> when there is none.
    /// </summary>
    public static (ExpressionSyntax Received, HandedCancelAnswer Answer)? Rebuilt(
        InvocationExpressionSyntax call, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        if (!HandsANamedValue(call) || !MayBeAHelper(call) || Callee(call, model, symbols, cancellationToken) is not (var called, var method, var declaration))
        {
            return null;
        }

        foreach (var (argument, parameter) in ResultArguments(call, called, method, model, symbols, cancellationToken))
        {
            if (!ResultStateGuards.AdmitsCancel(ResultStateGuards.At(call, ResultGuards.Key(argument), model, cancellationToken)))
            {
                continue;
            }

            var answer = Answer(method, declaration, parameter, model, symbols, Depth, cancellationToken);
            if (answer is HandedCancelAnswer.RebuildsAsFailure or HandedCancelAnswer.RebuildsAsSuccess)
            {
                return (argument, answer);
            }
        }

        return null;
    }

    /// <summary>Whether <paramref name="region"/> hands the result <paramref name="key"/> to a helper in the same file that passes a cancel of it up.</summary>
    public static bool HandsToAPassingHelper(SyntaxNode region, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        foreach (var node in ResultDealing.Walk(region))
        {
            if (node is InvocationExpressionSyntax call &&
                call.ArgumentList.Arguments.Any(argument => string.Equals(ResultGuards.Key(argument.Expression), key, StringComparison.Ordinal)) &&
                AnswerFor(call, key, model, symbols, Depth, cancellationToken) == HandedCancelAnswer.PassesUp)
            {
                return true;
            }
        }

        return false;
    }

    // A name, or a member access of names: a value held in a variable, a parameter or a field, never a call.
    private static bool IsNamedValue(ExpressionSyntax expression) => expression switch
    {
        IdentifierNameSyntax => true,
        ThisExpressionSyntax => true,
        MemberAccessExpressionSyntax member => IsNamedValue(member.Expression),
        _ => false,
    };

    // Why a syntactic gate before any symbol: only a method declared in this file that returns a result can be read, so a call whose name no such
    // declaration has is skipped without a lookup (r332). The names are gathered once per file, by declarations whose return type mentions Result;
    // a helper whose return type does not is skipped, which reads the call as before and reports nothing new.
    private static bool MayBeAHelper(InvocationExpressionSyntax call)
    {
        var name = call.Expression switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            GenericNameSyntax generic => generic.Identifier.ValueText,
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            _ => null,
        };

        return name is not null &&
               ResultMethodNames.GetValue(call.SyntaxTree, tree => new HashSet<string>(
                       tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
                           .Where(declaration => declaration.ReturnType.ToString().IndexOf("Result", StringComparison.Ordinal) >= 0)
                           .Select(declaration => declaration.Identifier.ValueText),
                       StringComparer.Ordinal))
                   .Contains(name);
    }

    private static bool HandsANamedValue(InvocationExpressionSyntax call) =>
        call.ArgumentList.Arguments.Any(argument => IsNamedValue(argument.Expression)) ||
        call.Expression is MemberAccessExpressionSyntax { Expression: { } receiver } && IsNamedValue(receiver);

    // The called method, when it returns a result and is declared in this file with a body.
    private static (IMethodSymbol Called, IMethodSymbol Method, MethodDeclarationSyntax Declaration)? Callee(
        InvocationExpressionSyntax call, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        if (model.GetSymbolInfo(call, cancellationToken).Symbol is not IMethodSymbol called ||
            (called.ReducedFrom ?? called).OriginalDefinition is not { } method ||
            method.DeclaringSyntaxReferences is not [{ } reference] ||
            !ReferenceEquals(reference.SyntaxTree, model.SyntaxTree) ||
            !symbols.IsUnion(method.ReturnType) ||
            reference.GetSyntax(cancellationToken) is not MethodDeclarationSyntax declaration)
        {
            return null;
        }

        return (called, method, declaration);
    }

    private static HandedCancelAnswer AnswerFor(
        InvocationExpressionSyntax call, string key, SemanticModel model, ResultCodeSymbols symbols, int depth, CancellationToken cancellationToken)
    {
        if (depth <= 0 || !MayBeAHelper(call) || Callee(call, model, symbols, cancellationToken) is not (var called, var method, var declaration))
        {
            return HandedCancelAnswer.Unknown;
        }

        foreach (var (argument, parameter) in ResultArguments(call, called, method, model, symbols, cancellationToken))
        {
            if (string.Equals(ResultGuards.Key(argument), key, StringComparison.Ordinal))
            {
                return Answer(method, declaration, parameter, model, symbols, depth, cancellationToken);
            }
        }

        return HandedCancelAnswer.Unknown;
    }

    // The arguments that are named values of a result type, each with the name of the parameter it is bound to (an extension's receiver included).
    private static IEnumerable<(ExpressionSyntax Argument, string Parameter)> ResultArguments(
        InvocationExpressionSyntax call, IMethodSymbol called, IMethodSymbol method, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        var offset = 0;
        if (called.ReducedFrom is not null)
        {
            if (call.Expression is MemberAccessExpressionSyntax { Expression: { } receiver } &&
                IsNamedValue(receiver) &&
                symbols.IsUnion(model.GetTypeInfo(receiver, cancellationToken).Type))
            {
                yield return (receiver, method.Parameters[0].Name);
            }

            offset = 1;
        }

        var arguments = call.ArgumentList.Arguments;
        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            if (!IsNamedValue(argument.Expression) || !symbols.IsUnion(model.GetTypeInfo(argument.Expression, cancellationToken).Type))
            {
                continue;
            }

            if (argument.NameColon is { } nameColon)
            {
                yield return (argument.Expression, nameColon.Name.Identifier.ValueText);
            }
            else if (index + offset < method.Parameters.Length)
            {
                yield return (argument.Expression, method.Parameters[index + offset].Name);
            }
        }
    }

    // Why the cache holds only the full-depth answer: an answer worked out with less depth left can be Unknown where the full one is not.
    private static HandedCancelAnswer Answer(
        IMethodSymbol method, MethodDeclarationSyntax declaration, string parameter, SemanticModel model, ResultCodeSymbols symbols, int depth,
        CancellationToken cancellationToken)
    {
        if (depth != Depth)
        {
            return Read(declaration, parameter, model, symbols, depth, cancellationToken);
        }

        var answers = Answered.GetValue(model.Compilation, _ => new ConcurrentDictionary<(IMethodSymbol, string), HandedCancelAnswer>(MethodAndParameter.Instance));
        if (answers.TryGetValue((method, parameter), out var known))
        {
            return known;
        }

        var answer = Read(declaration, parameter, model, symbols, depth, cancellationToken);
        answers.TryAdd((method, parameter), answer);
        return answer;
    }

    private static HandedCancelAnswer Read(
        MethodDeclarationSyntax declaration, string parameter, SemanticModel model, ResultCodeSymbols symbols, int depth, CancellationToken cancellationToken)
    {
        var reached = false;
        var allPassUp = true;
        foreach (var returned in ResultDealing.ReturnedExpressions(declaration))
        {
            foreach (var leaf in Leaves(returned))
            {
                if (!ResultStateGuards.AdmitsCancel(ResultStateGuards.At(leaf, parameter, model, cancellationToken)))
                {
                    continue;
                }

                reached = true;
                switch (Classify(leaf, parameter, model, symbols, depth, cancellationToken))
                {
                    case HandedCancelAnswer.RebuildsAsFailure:
                        return HandedCancelAnswer.RebuildsAsFailure;
                    case HandedCancelAnswer.RebuildsAsSuccess:
                        return HandedCancelAnswer.RebuildsAsSuccess;
                    case HandedCancelAnswer.Unknown:
                        allPassUp = false;
                        break;
                }
            }
        }

        return reached && allPassUp ? HandedCancelAnswer.PassesUp : HandedCancelAnswer.Unknown;
    }

    private static HandedCancelAnswer Classify(
        ExpressionSyntax leaf, string parameter, SemanticModel model, ResultCodeSymbols symbols, int depth, CancellationToken cancellationToken)
    {
        if (leaf is InvocationExpressionSyntax invocation)
        {
            if (CancelRebuild.IsNewFailure(invocation, model, symbols, cancellationToken))
            {
                return CancelRebuild.OnOwnStop(invocation, model, cancellationToken) ? HandedCancelAnswer.Unknown : HandedCancelAnswer.RebuildsAsFailure;
            }

            if (CancelRebuild.IsNewSuccess(invocation, model, symbols, cancellationToken))
            {
                return Mentions(invocation, parameter) ? HandedCancelAnswer.Unknown : HandedCancelAnswer.RebuildsAsSuccess;
            }
        }

        if (ResultDealing.Deals(leaf, parameter, model, symbols, cancellationToken) ||
            CancelRebuild.HandsToAReturner(leaf, parameter, model, symbols, cancellationToken))
        {
            return HandedCancelAnswer.PassesUp;
        }

        return leaf is InvocationExpressionSyntax nested ? AnswerFor(nested, parameter, model, symbols, depth - 1, cancellationToken) : HandedCancelAnswer.Unknown;
    }

    private static bool Mentions(SyntaxNode node, string parameter) =>
        node.DescendantNodes().OfType<IdentifierNameSyntax>().Any(name => string.Equals(name.Identifier.ValueText, parameter, StringComparison.Ordinal));

    // The results a returned expression can be: the arms of a conditional, through parentheses, await, ConfigureAwait, Task.FromResult and a union
    // made in words (`new Result<T>(Failure.From(...))`), which is the case it is handed.
    internal static IEnumerable<ExpressionSyntax> Leaves(ExpressionSyntax expression)
    {
        switch (expression)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                return Leaves(parenthesized.Expression);
            case AwaitExpressionSyntax awaited:
                return Leaves(awaited.Expression);
            case ConditionalExpressionSyntax conditional:
                return Leaves(conditional.WhenTrue).Concat(Leaves(conditional.WhenFalse));
            case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" } configured }:
                return Leaves(configured.Expression);
            case InvocationExpressionSyntax
                {
                    Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "FromResult" },
                    ArgumentList.Arguments: [{ } only],
                }:
                return Leaves(only.Expression);
            case ObjectCreationExpressionSyntax
                {
                    Type: SimpleNameSyntax { Identifier.ValueText: "Result" },
                    ArgumentList.Arguments: [{ } held],
                }:
                return Leaves(held.Expression);
            default:
                return [expression];
        }
    }

    // Method and parameter, the method compared as a symbol.
    private sealed class MethodAndParameter : IEqualityComparer<(IMethodSymbol Method, string Parameter)>
    {
        public static readonly MethodAndParameter Instance = new();

        public bool Equals((IMethodSymbol Method, string Parameter) x, (IMethodSymbol Method, string Parameter) y) =>
            SymbolEqualityComparer.Default.Equals(x.Method, y.Method) && string.Equals(x.Parameter, y.Parameter, StringComparison.Ordinal);

        public int GetHashCode((IMethodSymbol Method, string Parameter) obj) =>
            (SymbolEqualityComparer.Default.GetHashCode(obj.Method) * 397) ^ StringComparer.Ordinal.GetHashCode(obj.Parameter);
    }
}

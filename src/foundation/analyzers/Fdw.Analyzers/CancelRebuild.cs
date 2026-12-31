using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.Analyzers;

/// <summary>
/// Where a new failure is built in place of a received result that a cancel can reach (FDW-7824, FDW074): <c>if (!x.IsSuccess) return Failure(...)</c>.
/// A cancel is not a failure (FDW-6067), so that branch turns a cancel into a failure; the cancel should go up whole instead.
/// </summary>
/// <remarks>
/// <para>
/// The receivers are the results checked by the conditions that decide whether the failure runs: the conditions of the ifs and conditional expressions
/// around it, the left side of the <c>&amp;&amp;</c> and <c>||</c> it is on the right of, and the earlier ifs that exit in each block on the way up,
/// inside the member, lambda or local function the failure is in. A receiver counts when its type is a result. The failure is reported for the first
/// receiver a cancel can reach, as <see cref="ResultStateGuards"/> reads the checks around it: the same three-state reading FDW070 uses, so a branch
/// behind the cancel pass-up guard (<c>if (x.IsCancelled) return x;</c>) is never reported.
/// </para>
/// <para>
/// A failure is always new: <c>Failure(...)</c> carries no received result, whatever messages it is given. Carrying the result is passing it up instead,
/// with <c>PassUp</c>, <c>WithoutValue</c>, <c>Caused</c> or <c>Chain</c>, which this reading does not report because they are not a new failure. The code fix
/// (Fdw.CodeFixes) asks the same questions from the same source.
/// </para>
/// </remarks>
internal static class CancelRebuild
{
    private static readonly HashSet<string> StateChecks = new(StringComparer.Ordinal) { "IsSuccess", "IsFailure", "Error", "IsCancelled" };

    /// <summary>
    /// Whether <paramref name="invocation"/> builds a new failure: <c>Failure.From(...)</c>.
    /// </summary>
    public static bool IsNewFailure(InvocationExpressionSyntax invocation, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken) =>
        model.GetSymbolInfo(invocation, cancellationToken).Symbol is IMethodSymbol method && symbols.IsUnionFailureFactory(method);

    /// <summary>
    /// FDW074: the result a cancel of which reaches <paramref name="invocation"/> and becomes a failure there, or <see langword="null"/>. That is a new
    /// <c>Failure.From(...)</c>, or a call to a helper in the same file that rebuilds the handed cancel as a failure (<see cref="HandedCancel"/>). A
    /// <c>Chain</c> is neither: it is called on the result it keeps, and a cancel it is called on stays a cancel (FDW-7870).
    /// </summary>
    public static ExpressionSyntax? FailureACancelReaches(
        InvocationExpressionSyntax invocation, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        // Why the name is read before the symbol: FDW074 looks at every call with an argument or a receiver, and a symbol lookup per call cost
        // r332 a 45% slower compile; only a call named From can be the failure factory.
        if (invocation.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "From" } && IsNewFailure(invocation, model, symbols, cancellationToken))
        {
            return CancelReaching(invocation, model, symbols, cancellationToken);
        }

        // A helper in the same file that is handed the result and builds a new failure from its cancel (FDW-7870).
        return HandedCancel.Rebuilt(invocation, model, symbols, cancellationToken) is (var handed, HandedCancelAnswer.RebuildsAsFailure) ? handed : null;
    }

    /// <summary>
    /// Whether <paramref name="invocation"/> builds a new success: <c>Result.Succeeded(...)</c>, <c>Result&lt;T&gt;.Succeeded(...)</c> or
    /// <c>Result&lt;T&gt;.NoValue(...)</c> (FDW075).
    /// </summary>
    public static bool IsNewSuccess(InvocationExpressionSyntax invocation, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken) =>
        model.GetSymbolInfo(invocation, cancellationToken).Symbol is IMethodSymbol method && symbols.IsUnionSuccessFactory(method);

    /// <summary>
    /// FDW075: the result an exit of <paramref name="ifStatement"/> checks that a cancel skips, going on down the success path; <see langword="null"/>
    /// when there is none.
    /// </summary>
    /// <remarks>
    /// The exit is an <c>if</c> with no else whose branch ends in an exit that only a failure of x takes (its condition, when true, leaves x a failure
    /// and nothing else), with code after it in the block that a cancel of x reaches: the success path. An exit a success takes
    /// (<c>if (x.IsSuccess) return ...;</c>) leaves the failure path after it, which is FDW074's. Not counted:
    /// <list type="bullet">
    /// <item><description>an exit behind <c>x.IsFailure</c> or <c>x.Error</c> that passes x up, which is FDW072's;</description></item>
    /// <item><description>code after the exit that passes x up (<c>return x</c>), or that a later check protects first;</description></item>
    /// <item><description>code after it that builds a Success a cancel of x reaches, which FDW075 reports at the Success.</description></item>
    /// </list>
    /// </remarks>
    public static ExpressionSyntax? ExitACancelSkips(IfStatementSyntax ifStatement, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        if (ifStatement.Else is not null || ifStatement.Parent is not BlockSyntax block || !ResultGuards.EndsInExit(ifStatement.Statement))
        {
            return null;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var receiver in CheckedReceivers(ifStatement.Condition))
        {
            var key = ResultGuards.Key(receiver);
            if (!seen.Add(key) ||
                !symbols.IsUnion(model.GetTypeInfo(receiver, cancellationToken).Type) ||
                ResultStateGuards.When(ifStatement.Condition, key, true, model, cancellationToken) != ResultStateGuards.Failure ||
                (ReadsFailure(ifStatement.Condition, key) && FailureGuardPassUp.PassesUp(ifStatement.Statement, key, model, symbols, cancellationToken)))
            {
                continue;
            }

            if (ACancelGoesOn(block, ifStatement, key, model, symbols, cancellationToken))
            {
                return receiver;
            }
        }

        return null;
    }

    /// <summary>
    /// FDW075: the result whose cancel skips what <paramref name="ifStatement"/> does with it, a failure-only act, and goes on as if it succeeded;
    /// <see langword="null"/> when there is none (FDW-7870).
    /// </summary>
    /// <remarks>
    /// The <c>if</c> has no else, its branch does not end in an exit, and its condition, when true, leaves x a failure only. Its branch deals with x
    /// (passes it on through Caused, Chain, PassUp, WithoutValue, WithDetails or a ResultTypes Process), and no later code of the member deals with x
    /// (FDW072's reading, which stops at a reassignment). A cancel then skips the only thing done with x: FlowExecutor:152 before 9800737522,
    /// <c>if (result.IsFailure) Stop(.., FlowFailures.Caused(.., result));</c>, let a component's cancel run on. The exit form is ExitACancelSkips.
    /// </remarks>
    public static ExpressionSyntax? ActACancelSkips(IfStatementSyntax ifStatement, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        if (ifStatement.Else is not null || ResultGuards.EndsInExit(ifStatement.Statement))
        {
            return null;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var receiver in CheckedReceivers(ifStatement.Condition))
        {
            var key = ResultGuards.Key(receiver);
            if (seen.Add(key) &&
                symbols.IsUnion(model.GetTypeInfo(receiver, cancellationToken).Type) &&
                ResultStateGuards.When(ifStatement.Condition, key, true, model, cancellationToken) == ResultStateGuards.Failure &&
                ResultStateGuards.AdmitsCancel(ResultStateGuards.At(ifStatement, key, model, cancellationToken)) &&
                ResultDealing.Deals(ifStatement.Statement, key, model, symbols, cancellationToken) &&
                !FailureGuardPassUp.LaterCodeDeals(ifStatement, key, model, symbols, cancellationToken))
            {
                return receiver;
            }
        }

        return null;
    }

    /// <summary>
    /// FDW075: the arm of <paramref name="conditional"/> a cancel of a checked result takes while the other arm passes that result up, with the result;
    /// <see langword="null"/> when there is none.
    /// </summary>
    /// <remarks>
    /// <c>loaded.IsFailure || stageKey is null ? loaded : await Sweep()</c> sweeps after a cancelled load, and <c>run.IsFailure || ended.IsSuccess ? run
    /// : ended</c> answers a cancelled step with another result (r320). An arm that builds a Success the cancel reaches is left to the Success. The pure
    /// guard, <c>x.IsFailure ? x : ...</c>, whose true arm no cancel takes, is FDW072's.
    /// </remarks>
    public static (ExpressionSyntax Arm, ExpressionSyntax Received)? ArmACancelTakes(
        ConditionalExpressionSyntax conditional, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var receiver in CheckedReceivers(conditional.Condition))
        {
            var key = ResultGuards.Key(receiver);
            if (!seen.Add(key) || !symbols.IsUnion(model.GetTypeInfo(receiver, cancellationToken).Type))
            {
                continue;
            }

            // Why the states where the conditional runs: a guard before it (the cancel pass-up guard the fix writes) leaves no cancel to take an arm.
            var reaching = ResultStateGuards.At(conditional, key, model, cancellationToken);
            var trueDeals = PassesUp(conditional.WhenTrue, key, model, symbols, cancellationToken);
            var falseDeals = PassesUp(conditional.WhenFalse, key, model, symbols, cancellationToken);
            var arm = (trueDeals, falseDeals) switch
            {
                (true, false) when !FailureGuardOnly(conditional.Condition, key, true) &&
                                   ResultStateGuards.AdmitsCancel(reaching & ResultStateGuards.When(conditional.Condition, key, false, model, cancellationToken)) => conditional.WhenFalse,
                (false, true) when !FailureGuardOnly(conditional.Condition, key, false) &&
                                   ResultStateGuards.AdmitsCancel(reaching & ResultStateGuards.When(conditional.Condition, key, true, model, cancellationToken)) => conditional.WhenTrue,
                _ => null,
            };

            if (arm is not null &&
                !HandsOn(arm, key) &&
                !BuildsASuccessACancelReaches(arm, key, model, symbols, cancellationToken) &&
                !PassesUpAnother(arm, key, conditional.Condition, model, symbols, cancellationToken))
            {
                return (arm, receiver);
            }
        }

        return null;
    }

    // Why an arm that hands x on to a call is left alone: it is `if (!x.IsSuccess) return Call(x);` written as a conditional, which no FDW075 shape
    // reports, and the two must read the same (fdw-7542, r322: UiFeedbackStore `p.IsSuccess ? p : await Undo(id, p, ct)`). What the callee answers
    // a cancel with is the callee's to answer: FDW074 and FDW075 read it there, and a callee they cannot read is FDW-7870's helper gap.
    private static bool HandsOn(ExpressionSyntax arm, string key)
    {
        foreach (var node in ResultDealing.Walk(arm))
        {
            if (node is InvocationExpressionSyntax invocation &&
                invocation.ArgumentList.Arguments.Any(argument => string.Equals(ResultGuards.Key(argument.Expression), key, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    // Why an arm that passes up another result the condition checks is left alone: which of two received results answers for both is the code's
    // choice (`!run.IsSuccess || ended.IsSuccess ? run : ended` answers a cancelled end piece with the run's own outcome), and no reading of
    // the checks can tell a right choice from a wrong one.
    private static bool PassesUpAnother(ExpressionSyntax arm, string key, ExpressionSyntax condition, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        foreach (var other in CheckedReceivers(condition))
        {
            var otherKey = ResultGuards.Key(other);
            if (!string.Equals(otherKey, key, StringComparison.Ordinal) && PassesUp(arm, otherKey, model, symbols, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    // A region passes x up when it deals with x (ResultDealing) or hands x to a member that declares it returns what that argument carries.
    private static bool PassesUp(SyntaxNode region, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken) =>
        ResultDealing.Deals(region, key, model, symbols, cancellationToken) ||
        HandsToAReturner(region, key, model, symbols, cancellationToken) ||
        HandedCancel.HandsToAPassingHelper(region, key, model, symbols, cancellationToken);

    // Why a member that returns its argument's codes passes a cancel up: [ReturnsCodesOfArgument] states that the member returns what that argument
    // carries, and since the flip a failure cannot carry the cancelled code 10010 (FDW-6067), so the cancel comes back a cancel (r322:
    // ConnectionFailures.RaisedBy, `result.IsSuccess ? result : ConnectionFailures.RaisedBy<T>(result, connectionId)`).
    internal static bool HandsToAReturner(SyntaxNode region, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        foreach (var node in ResultDealing.Walk(region))
        {
            if (node is not InvocationExpressionSyntax invocation ||
                model.GetSymbolInfo(invocation, cancellationToken).Symbol is not IMethodSymbol called)
            {
                continue;
            }

            var named = DeclaredResultCodes.NamedParameters((called.ReducedFrom ?? called).OriginalDefinition, symbols);
            if (named.Count == 0)
            {
                continue;
            }

            // An extension called on its receiver (`x.Helper(..)`): the receiver is its `this` parameter, and the arguments start after it.
            if (called.ReducedFrom is { Parameters.Length: > 0 } extension &&
                invocation.Expression is MemberAccessExpressionSyntax { Expression: { } receiver } &&
                string.Equals(ResultGuards.Key(receiver), key, StringComparison.Ordinal) &&
                named.Contains(extension.Parameters[0].Name, StringComparer.Ordinal))
            {
                return true;
            }

            var parameters = called.Parameters;
            var arguments = invocation.ArgumentList.Arguments;
            for (var index = 0; index < arguments.Count; index++)
            {
                if (!string.Equals(ResultGuards.Key(arguments[index].Expression), key, StringComparison.Ordinal))
                {
                    continue;
                }

                var parameter = arguments[index].NameColon is { } nameColon
                    ? nameColon.Name.Identifier.ValueText
                    : index < parameters.Length ? parameters[index].Name : null;
                if (parameter is not null && named.Contains(parameter, StringComparer.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The pure failure guard FDW072 reads: the side that passes x up is taken by no cancel and the condition reads x.IsFailure or x.Error.
    private static bool FailureGuardOnly(ExpressionSyntax condition, string key, bool passingSide) =>
        ReadsFailure(condition, key) && !ResultStateGuards.AdmitsCancel(ResultStateGuards.When(condition, key, passingSide));

    // Whether, after the exit, a statement a cancel of the result reaches does something: the walk stops at a statement a cancel can no longer reach (a
    // later check protects it), at one that passes the result up, or at one that builds a Success the cancel reaches (FDW075 reports that one).
    private static bool ACancelGoesOn(BlockSyntax block, IfStatementSyntax exit, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        var after = false;
        foreach (var statement in block.Statements)
        {
            if (!after)
            {
                after = ReferenceEquals(statement, exit);
                continue;
            }

            if (statement is LocalFunctionStatementSyntax or EmptyStatementSyntax)
            {
                continue;
            }

            // Why code no success reaches stops the walk: after an exit a success takes and one only a failure takes, what is left is the cancel's
            // own path (TdsRequestEnd answers a cancel with DONE_ATTN there), not a success path a cancel slips down (fdw-7542, r322).
            var reaching = ResultStateGuards.At(statement, key, model, cancellationToken);
            if (!ResultStateGuards.AdmitsCancel(reaching) ||
                (reaching & ResultStateGuards.Success) == 0 ||
                PassesUp(statement, key, model, symbols, cancellationToken) ||
                BuildsASuccessACancelReaches(statement, key, model, symbols, cancellationToken))
            {
                return false;
            }

            // Why a check of the result is passed over: it is the next reading of it, and the code after it is where a cancel goes on.
            if (Checks(statement, key))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private static bool BuildsASuccessACancelReaches(SyntaxNode region, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        foreach (var node in ResultDealing.Walk(region))
        {
            if (node is InvocationExpressionSyntax invocation &&
                IsNewSuccess(invocation, model, symbols, cancellationToken) &&
                CancelReaching(invocation, model, symbols, cancellationToken) is { } received &&
                string.Equals(ResultGuards.Key(received), key, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // `x.IsFailure` or `x.Error` anywhere in the condition: FDW072 reads such a guard that passes x up.
    private static bool ReadsFailure(ExpressionSyntax condition, string key)
    {
        foreach (var node in condition.DescendantNodesAndSelf())
        {
            if (node is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "IsFailure" or "Error" } member &&
                string.Equals(ResultGuards.Key(member.Expression), key, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The first result checked around <paramref name="failure"/> that a cancel can reach it with; <see langword="null"/> when there is none.
    /// </summary>
    public static ExpressionSyntax? CancelReaching(SyntaxNode failure, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        if (OnOwnStop(failure, model, cancellationToken))
        {
            return null;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var condition in GuardingConditions(failure))
        {
            foreach (var receiver in CheckedReceivers(condition))
            {
                var key = ResultGuards.Key(receiver);
                if (seen.Add(key) &&
                    symbols.IsUnion(model.GetTypeInfo(receiver, cancellationToken).Type) &&
                    ResultStateGuards.AdmitsCancel(ResultStateGuards.At(failure, key, model, cancellationToken)))
                {
                    return receiver;
                }
            }
        }

        return null;
    }

    // Why a failure on the code's own stop is not a cancel turned into a failure: where a source the code made itself has stopped the call and the
    // caller's token has not, the cancel the call answers is the code's own limit, which it reports as a failure by design (r316: GraphDataSetRunner's
    // time limit). The guard states both, so a caller's cancel never takes that branch.
    internal static bool OnOwnStop(SyntaxNode failure, SemanticModel model, CancellationToken cancellationToken)
    {
        for (var current = failure; current.Parent is { } parent; current = parent)
        {
            if (parent is MemberDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax)
            {
                return false;
            }

            var condition = parent switch
            {
                IfStatementSyntax ifStatement when ReferenceEquals(current, ifStatement.Statement) => ifStatement.Condition,
                ConditionalExpressionSyntax conditional when ReferenceEquals(current, conditional.WhenTrue) => conditional.Condition,
                _ => null,
            };
            if (condition is not null && StatesOwnStop(condition, model, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    // `own.IsCancellationRequested && !caller.IsCancellationRequested`, own a CancellationTokenSource and caller a CancellationToken, in any order
    // within one chain of &&.
    private static bool StatesOwnStop(ExpressionSyntax condition, SemanticModel model, CancellationToken cancellationToken)
    {
        var ownStopped = false;
        var callerNot = false;
        foreach (var conjunct in Conjuncts(condition))
        {
            switch (conjunct)
            {
                case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "IsCancellationRequested" } own
                    when IsOfType(own.Expression, "System.Threading.CancellationTokenSource", model, cancellationToken):
                    ownStopped = true;
                    break;
                case PrefixUnaryExpressionSyntax { Operand: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "IsCancellationRequested" } caller } negated
                    when negated.IsKind(SyntaxKind.LogicalNotExpression) &&
                         IsOfType(caller.Expression, "System.Threading.CancellationToken", model, cancellationToken):
                    callerNot = true;
                    break;
            }
        }

        return ownStopped && callerNot;
    }

    private static IEnumerable<ExpressionSyntax> Conjuncts(ExpressionSyntax condition)
    {
        switch (condition)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                foreach (var inner in Conjuncts(parenthesized.Expression))
                {
                    yield return inner;
                }

                break;
            case BinaryExpressionSyntax both when both.IsKind(SyntaxKind.LogicalAndExpression):
                foreach (var inner in Conjuncts(both.Left))
                {
                    yield return inner;
                }

                foreach (var inner in Conjuncts(both.Right))
                {
                    yield return inner;
                }

                break;
            default:
                yield return condition;
                break;
        }
    }

    private static bool IsOfType(ExpressionSyntax expression, string typeName, SemanticModel model, CancellationToken cancellationToken) =>
        string.Equals(model.GetTypeInfo(expression, cancellationToken).Type?.ToDisplayString(), typeName, StringComparison.Ordinal);

    /// <summary>Whether <paramref name="node"/> holds a check of the result named <paramref name="key"/>, leaving out lambdas and local functions.</summary>
    public static bool Checks(SyntaxNode node, string key)
    {
        foreach (var inner in ResultDealing.Walk(node))
        {
            if (inner is ExpressionSyntax expression)
            {
                foreach (var receiver in CheckedReceivers(expression, deep: false))
                {
                    if (string.Equals(ResultGuards.Key(receiver), key, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    // The conditions that decide whether `node` runs, from the nearest out, up to the member, lambda or local function it is in.
    private static IEnumerable<ExpressionSyntax> GuardingConditions(SyntaxNode node)
    {
        for (var current = node; current.Parent is { } parent; current = parent)
        {
            if (parent is MemberDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax)
            {
                yield break;
            }

            switch (parent)
            {
                case IfStatementSyntax ifStatement when ReferenceEquals(current, ifStatement.Statement):
                    yield return ifStatement.Condition;
                    break;
                case ElseClauseSyntax { Parent: IfStatementSyntax ifStatement }:
                    yield return ifStatement.Condition;
                    break;
                case ConditionalExpressionSyntax conditional when !ReferenceEquals(current, conditional.Condition):
                    yield return conditional.Condition;
                    break;
                case BinaryExpressionSyntax binary when
                    ReferenceEquals(current, binary.Right) &&
                    (binary.IsKind(SyntaxKind.LogicalAndExpression) || binary.IsKind(SyntaxKind.LogicalOrExpression)):
                    yield return binary.Left;
                    break;
                case BlockSyntax block when current is StatementSyntax statement:
                    foreach (var sibling in block.Statements)
                    {
                        if (sibling.SpanStart >= statement.SpanStart)
                        {
                            break;
                        }

                        if (sibling is IfStatementSyntax exit && ResultGuards.EndsInExit(exit.Statement))
                        {
                            yield return exit.Condition;
                        }
                    }

                    break;
            }
        }
    }

    // The receivers a condition checks: `x` in x.IsSuccess, x.IsFailure, x.Error, x.IsCancelled and
    // `x is { ... }`, through parentheses, ! and the logical operators (or, with deep false, the one expression itself).
    private static IEnumerable<ExpressionSyntax> CheckedReceivers(ExpressionSyntax condition, bool deep = true)
    {
        var pending = new Stack<ExpressionSyntax>();
        pending.Push(condition);
        while (pending.Count > 0)
        {
            var expression = pending.Pop();
            switch (expression)
            {
                case ParenthesizedExpressionSyntax parenthesized when deep:
                    pending.Push(parenthesized.Expression);
                    break;
                case PrefixUnaryExpressionSyntax negated when deep && negated.IsKind(SyntaxKind.LogicalNotExpression):
                    pending.Push(negated.Operand);
                    break;
                case BinaryExpressionSyntax binary when deep &&
                    (binary.IsKind(SyntaxKind.LogicalAndExpression) || binary.IsKind(SyntaxKind.LogicalOrExpression)):
                    pending.Push(binary.Right);
                    pending.Push(binary.Left);
                    break;
                case MemberAccessExpressionSyntax member when StateChecks.Contains(member.Name.Identifier.ValueText):
                    yield return member.Expression;
                    break;
                // Why HasSucceeded is a check (FDW-8864, r743: StreamRecordsEndpointBase): on the unions it is how a value is read, and
                // `if (!x.HasSucceeded(out var v)) return;` after a failure exit is where the cancel is dealt with, not code a cancel goes on to.
                case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "HasSucceeded" } succeeded }:
                    yield return succeeded.Expression;
                    break;
                // Why only a pattern that tests a state: `x is { } y` is a null test and says nothing about whether x succeeded (r307: RestProtocolBase,
                // GraphDataSetRunner were reported for one).
                case IsPatternExpressionSyntax { Pattern: RecursivePatternSyntax { PropertyPatternClause: { } clause } } pattern
                    when clause.Subpatterns.Any(sub => sub.NameColon is { } name && StateChecks.Contains(name.Name.Identifier.ValueText)):
                    yield return pattern.Expression;
                    break;
            }
        }
    }
}

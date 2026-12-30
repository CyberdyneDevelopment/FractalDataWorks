using System;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.Analyzers;

/// <summary>
/// Which of the three states a result can be in (a success, a failure, a cancel) a read of it can see, from the checks it sits behind (FDW-6062).
/// </summary>
/// <remarks>
/// <para>
/// Why apart from <see cref="ResultGuards"/>: that class answers with two states, as FDW057 and FDW064 have always read a result, and
/// it is left exactly as it is so those rules report what they reported. This class reads the same shapes as Fdw.Results answers them, a cancel
/// being not a failure (FDW-6067): <c>IsSuccess</c> is true for a success only, <c>IsFailure</c> and <c>Error</c> for a failure only, and
/// <c>IsCancelled</c> for a cancel only; <c>Status.IsSuccess</c> and <c>Status.IsFailure</c> read the same as the result's own (FDW-6674). FDW070 reports where the two answers differ: a check that proves a success with two states and lets a
/// cancel through with three.
/// </para>
/// <para>
/// A state set is a mask of <see cref="Success"/>, <see cref="Failure"/> and <see cref="Cancelled"/>. A condition leaves, when true or false, the
/// states it is consistent with; a check it does not know leaves <see cref="Any"/>. Every check on the way to a read is a fact, and the read can
/// see the states every fact leaves, so the facts are intersected: <c>if (r.IsCancelled) return; if (r.IsFailure) return;</c> leaves a success.
/// The match of the receiver is by its text, as <see cref="ResultGuards.Key"/> makes it.
/// </para>
/// </remarks>
internal static class ResultStateGuards
{
    /// <summary>The result succeeded.</summary>
    public const int Success = 1;

    /// <summary>The result failed.</summary>
    public const int Failure = 2;

    /// <summary>The result was cancelled.</summary>
    public const int Cancelled = 4;

    /// <summary>Any of the three.</summary>
    public const int Any = Success | Failure | Cancelled;

    // Why a limit on predicates read inside predicates: a body may call another predicate, and one may call itself.
    private const int PredicateDepth = 4;

    /// <summary>The states the result named <paramref name="receiver"/> can be in where <paramref name="access"/> runs.</summary>
    /// <param name="access">The node where the result is read.</param>
    /// <param name="receiver">The result's text, as <see cref="ResultGuards.Key"/> makes it.</param>
    /// <param name="model">With it, a bool predicate in source the result is handed to is read by its body (FDW075); without it, a call is read as nothing.</param>
    /// <param name="cancellationToken">Cancels the read of a predicate's symbol.</param>
    public static int At(SyntaxNode access, string receiver, SemanticModel? model = null, CancellationToken cancellationToken = default)
    {
        var states = model is not null && AnswersNoCancel(access, receiver, model, cancellationToken) ? Any & ~Cancelled : Any;
        for (var current = access; current.Parent is { } parent; current = parent)
        {
            states &= Enclosing(current, parent, receiver, model, cancellationToken) & PriorExits(current, parent, receiver, model, cancellationToken, out var reassigning);

            // Why the walk stops at a reassignment: from there up, every check read the variable's earlier result, and says nothing about the one
            // it holds at the read (FDW-7353). What the variable holds after the reassigning statement is read forward through it: a path that
            // assigns it keeps the checks after its latest assignment, and a path that does not carries the states before the statement, which are
            // the states At reads at the statement itself (r329: `if (!skip) { added = Next(); if (!added.IsSuccess) return added; }`).
            if (reassigning is not null)
            {
                var (assigned, carried) = Flow(reassigning, receiver, (0, Any), model, cancellationToken);
                return states & (assigned | (carried == 0 ? 0 : carried & At(reassigning, receiver, model, cancellationToken)));
            }

            // A loop that assigns the variable carries the value of the pass before into the read, so leaving its body stops the walk too.
            if (LoopReassigns(current, parent, receiver))
            {
                return states;
            }
        }

        return states;
    }

    /// <summary>The states <paramref name="condition"/> leaves the result named <paramref name="receiver"/> in when it is <paramref name="outcome"/>.</summary>
    /// <param name="condition">The condition.</param>
    /// <param name="receiver">The result's text, as <see cref="ResultGuards.Key"/> makes it.</param>
    /// <param name="outcome">Whether the condition is true or false.</param>
    /// <param name="model">With it, a bool predicate in source the result is handed to is read by its body (FDW075); without it, a call is read as nothing.</param>
    /// <param name="cancellationToken">Cancels the read of a predicate's symbol.</param>
    public static int When(ExpressionSyntax condition, string receiver, bool outcome, SemanticModel? model = null, CancellationToken cancellationToken = default) =>
        When(condition, receiver, outcome, model, PredicateDepth, cancellationToken);

    private static int When(ExpressionSyntax condition, string receiver, bool outcome, SemanticModel? model, int depth, CancellationToken cancellationToken)
    {
        switch (condition)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                return When(parenthesized.Expression, receiver, outcome, model, depth, cancellationToken);
            case PrefixUnaryExpressionSyntax negated when negated.IsKind(SyntaxKind.LogicalNotExpression):
                return When(negated.Operand, receiver, !outcome, model, depth, cancellationToken);
            case BinaryExpressionSyntax both when both.IsKind(SyntaxKind.LogicalAndExpression):
                return outcome
                    ? When(both.Left, receiver, true, model, depth, cancellationToken) & When(both.Right, receiver, true, model, depth, cancellationToken)
                    : OnlyRightMakes(both, receiver)
                        ? When(both.Right, receiver, false, model, depth, cancellationToken)
                        : When(both.Left, receiver, false, model, depth, cancellationToken) | When(both.Right, receiver, false, model, depth, cancellationToken);
            case BinaryExpressionSyntax either when either.IsKind(SyntaxKind.LogicalOrExpression):
                return outcome
                    ? OnlyRightMakes(either, receiver)
                        ? When(either.Right, receiver, true, model, depth, cancellationToken)
                        : When(either.Left, receiver, true, model, depth, cancellationToken) | When(either.Right, receiver, true, model, depth, cancellationToken)
                    : When(either.Left, receiver, false, model, depth, cancellationToken) & When(either.Right, receiver, false, model, depth, cancellationToken);
            case MemberAccessExpressionSyntax member when string.Equals(ResultGuards.Key(member.Expression), receiver, StringComparison.Ordinal):
                return Check(member.Name.Identifier.ValueText, outcome);
            case IsPatternExpressionSyntax pattern when string.Equals(ResultGuards.Key(pattern.Expression), receiver, StringComparison.Ordinal):
                return Pattern(pattern.Pattern, outcome);
            case BinaryExpressionSyntax compared when (compared.IsKind(SyntaxKind.EqualsExpression) || compared.IsKind(SyntaxKind.NotEqualsExpression)) &&
                                                       ComparesWithNull(compared, receiver):
                // `x == null` true and `x != null` false leave no result, as the null patterns do.
                return outcome == compared.IsKind(SyntaxKind.EqualsExpression) ? 0 : Any;
            case InvocationExpressionSyntax
                {
                    Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "FailureCategory" } } category,
                    ArgumentList.Arguments: [{ } argument],
                } when category.Name.Identifier.ValueText.StartsWith("Is", StringComparison.Ordinal) &&
                       string.Equals(ResultGuards.Key(argument.Expression), receiver, StringComparison.Ordinal):
                return CategoryCheck(outcome);
            case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "HasSucceeded" } succeeded }
                when string.Equals(ResultGuards.Key(succeeded.Expression), receiver, StringComparison.Ordinal):
                // A union's HasSucceeded (FDW-8212) is true for a success, and for a None whose value type can hold null, which is a success
                // here; false leaves a None of a type that cannot hold null as well, so it excludes nothing
                // there. Where the value can hold null no None answers false, so false is a failure or a cancel (FDW-8864, r739: OrchestrationExecutor
                // throws the cancel after its failure exit inside `!result.HasSucceeded(...)`, and a success read on that path made it a cancel going on).
                return outcome ? Success : NoneAnswersYes(succeeded.Expression, model, cancellationToken) ? Failure | Cancelled : Any;
            case InvocationExpressionSyntax call when model is not null && depth > 0 && Predicate(call, receiver, model, cancellationToken) is (var body, var parameter):
                // The body of a predicate in another file is read by its syntax alone: a call in it is then read as nothing.
                return When(body, parameter, outcome, ReferenceEquals(body.SyntaxTree, model.SyntaxTree) ? model : null, depth - 1, cancellationToken);
            default:
                return Any;
        }
    }

    // Whether the receiver is a union Result<T> whose None answers yes to HasSucceeded: T is a reference type or a Nullable<T>. A 1.x result, an
    // unconstrained T and a read with no semantic model are not proven, so their false outcome keeps every state.
    private static bool NoneAnswersYes(ExpressionSyntax receiver, SemanticModel? model, CancellationToken cancellationToken) =>
        model is not null &&
        model.GetTypeInfo(receiver, cancellationToken).Type is INamedTypeSymbol { TypeArguments: [{ } value] } type &&
        ResultCodeSymbols.For(model.Compilation).IsUnion(type) &&
        (value.IsReferenceType || value.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T);

    // Why a category check proves a failure when true: FailureCategory reads a category only for a result whose status is a failure, and answers
    // none for a cancel or a success (FDW-6060), so `FailureCategory.IsMissing(x)` holds only for a failure. False says nothing (r307:
    // ConnectionDisabledStates, GraphDataSetSources).
    private static int CategoryCheck(bool outcome) => outcome ? Failure : Any;

    // Why a call only the right operand makes has no state on the path the left decides alone: in `a && Call() is { IsSuccess: false } r` the
    // call runs only when `a` holds, so where `a` is false there is no such result at all, not a result in any state (r316:
    // UpdateGraphDataSetEndpointBase). A local or a field exists either way, so it keeps the union.
    private static bool OnlyRightMakes(BinaryExpressionSyntax binary, string receiver) =>
        Makes(binary.Right, receiver) && !Makes(binary.Left, receiver);

    private static bool Makes(SyntaxNode node, string receiver) =>
        node.DescendantNodesAndSelf().Any(inner =>
            inner is InvocationExpressionSyntax or AwaitExpressionSyntax &&
            string.Equals(ResultGuards.Key((ExpressionSyntax)inner), receiver, StringComparison.Ordinal));

    private static bool ComparesWithNull(BinaryExpressionSyntax compared, string receiver) =>
        (compared.Right.IsKind(SyntaxKind.NullLiteralExpression) && string.Equals(ResultGuards.Key(compared.Left), receiver, StringComparison.Ordinal)) ||
        (compared.Left.IsKind(SyntaxKind.NullLiteralExpression) && string.Equals(ResultGuards.Key(compared.Right), receiver, StringComparison.Ordinal));

    // Why a predicate's body says what its call says: a method that returns bool from one expression answers that expression with its parameter bound
    // to the argument, so `IsRefusal(x)`, whose body is `result.IsFailure && !IsUndetermined(result)`, is true for a failure of x only (fdw-7542,
    // r322: WorkspaceAccessRefusals). Read only from source: a member from metadata, a body of more than one return, or an argument that is not the
    // result itself is read as nothing, as any call was before; nothing is assumed of a body that cannot be read.
    private static (ExpressionSyntax Body, string Parameter)? Predicate(InvocationExpressionSyntax call, string receiver, SemanticModel model, CancellationToken cancellationToken)
    {
        if (model.GetSymbolInfo(call, cancellationToken).Symbol is not IMethodSymbol { ReturnType.SpecialType: SpecialType.System_Boolean } called)
        {
            return null;
        }

        var method = called.ReducedFrom ?? called;
        if (method.DeclaringSyntaxReferences is not [{ } reference] ||
            reference.GetSyntax(cancellationToken) is not MethodDeclarationSyntax declaration ||
            (declaration.ExpressionBody?.Expression ?? (declaration.Body?.Statements is [ReturnStatementSyntax { Expression: { } returned }] ? returned : null)) is not { } body)
        {
            return null;
        }

        // An extension called on its receiver (`x.IsRefusal()`): the receiver is its first parameter, and the arguments start after it.
        var offset = 0;
        if (called.ReducedFrom is not null)
        {
            if (call.Expression is MemberAccessExpressionSyntax { Expression: { } target } &&
                string.Equals(ResultGuards.Key(target), receiver, StringComparison.Ordinal))
            {
                return (body, method.Parameters[0].Name);
            }

            offset = 1;
        }

        var arguments = call.ArgumentList.Arguments;
        for (var index = 0; index < arguments.Count; index++)
        {
            if (!string.Equals(ResultGuards.Key(arguments[index].Expression), receiver, StringComparison.Ordinal))
            {
                continue;
            }

            if (arguments[index].NameColon is { } nameColon)
            {
                return (body, nameColon.Name.Identifier.ValueText);
            }

            return index + offset < method.Parameters.Length ? (body, method.Parameters[index + offset].Name) : null;
        }

        return null;
    }

    // Why a stated producer leaves no cancel: a method that states [AnswersNoCancel] answers a success or a failure only (FDW-7895: RecordCommitted
    // runs on CancellationToken.None, and the audit helpers return only its result). Read only where it cannot be wrong: the result is a local
    // declared once in the member around the read, from a call to such a method (through await, ConfigureAwait and GetAwaiter().GetResult()), and never assigned again
    // (no assignment, tuple assignment, out or ref of it). Anything else keeps every state; nothing is assumed of a method that states nothing.
    internal static bool AnswersNoCancel(SyntaxNode access, string receiver, SemanticModel model, CancellationToken cancellationToken)
    {
        if (!SyntaxFacts.IsValidIdentifier(receiver) ||
            access.FirstAncestorOrSelf<SyntaxNode>(node =>
                node is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax or AccessorDeclarationSyntax) is not { } member)
        {
            return false;
        }

        VariableDeclaratorSyntax? declared = null;
        foreach (var node in member.DescendantNodes())
        {
            switch (node)
            {
                case VariableDeclaratorSyntax declarator when string.Equals(declarator.Identifier.ValueText, receiver, StringComparison.Ordinal) &&
                                                              InScope(declarator, access):
                    if (declared is not null)
                    {
                        return false;
                    }

                    declared = declarator;
                    break;
                case AssignmentExpressionSyntax assignment when Names(assignment.Left, receiver):
                    return false;
                case ArgumentSyntax argument when !argument.RefKindKeyword.IsKind(SyntaxKind.None) && Names(argument.Expression, receiver):
                    return false;
            }
        }

        var value = declared?.Initializer?.Value;
        while (true)
        {
            switch (value)
            {
                case AwaitExpressionSyntax awaited:
                    value = awaited.Expression;
                    continue;
                case ParenthesizedExpressionSyntax parenthesized:
                    value = parenthesized.Expression;
                    continue;
                case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" } configured }:
                    value = configured.Expression;
                    continue;
                // Why the blocking wait too (FDW-8864, r746: ApiEndpointRegistration.ReadEndpoint): where no asynchronous form exists the call is
                // waited for with GetAwaiter().GetResult(), and the result is still the producer's.
                case InvocationExpressionSyntax
                {
                    Expression: MemberAccessExpressionSyntax
                    {
                        Name.Identifier.ValueText: "GetResult",
                        Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "GetAwaiter" } awaiter },
                    },
                }:
                    value = awaiter.Expression;
                    continue;
            }

            break;
        }

        return value is InvocationExpressionSyntax call &&
               model.GetSymbolInfo(call, cancellationToken).Symbol is IMethodSymbol called &&
               (StatesNoCancel(called) || RunsToTheEnd(call, model, cancellationToken));
    }

    // Why a declaration whose scope does not hold the read is passed over (FDW-8864, r741: FlowLoadDestination.Run declares `cleared` in two blocks):
    // C# lets separate blocks each declare a local of one name, and only the one in scope at the read is the result read there. A local in a switch
    // section is in scope across the whole switch.
    private static bool InScope(VariableDeclaratorSyntax declarator, SyntaxNode access) =>
        declarator.Parent?.Parent switch
        {
            LocalDeclarationStatementSyntax { Parent: SwitchSectionSyntax { Parent: { } switchStatement } } => switchStatement.Span.Contains(access.Span),
            LocalDeclarationStatementSyntax { Parent: { } block } => block.Span.Contains(access.Span),
            { } owner => owner.Span.Contains(access.Span),
            null => false,
        };

    /// <summary>Whether <paramref name="method"/> (or the extension it is reduced from) states <c>[AnswersNoCancel]</c> (Fdw.Results).</summary>
    internal static bool StatesNoCancel(IMethodSymbol method) =>
        (method.ReducedFrom ?? method).OriginalDefinition.GetAttributes().Any(attribute =>
            attribute.AttributeClass is { Name: "AnswersNoCancelAttribute" } declaration &&
            string.Equals(declaration.ContainingNamespace.ToDisplayString(), "Fdw.Results", StringComparison.Ordinal));

    // Why a call that ran on None answers no cancel (FDW-7870, the coordinator's yes): a cancel is returned only for the caller's own token
    // (FDW-6051, FDW-6064; an OperationCanceledException nobody asked for is a failure), and CancellationToken.None or default can never be
    // cancelled. Read only as agreed: at least one CancellationToken argument, every one of them None or default, and no result handed in as an
    // argument or a receiver, so no received cancel can pass through. A callee that returns a cancelled result it holds itself is not seen.
    internal static bool RunsToTheEnd(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellationToken)
    {
        var symbols = ResultCodeSymbols.For(model.Compilation);
        if (call.Expression is MemberAccessExpressionSyntax { Expression: { } receiver } &&
            symbols.IsUnion(model.GetTypeInfo(receiver, cancellationToken).Type))
        {
            return false;
        }

        var tokens = 0;
        foreach (var argument in call.ArgumentList.Arguments)
        {
            var type = model.GetTypeInfo(argument.Expression, cancellationToken);
            if (symbols.IsUnion(type.Type))
            {
                return false;
            }

            if (type.ConvertedType is not { Name: "CancellationToken" } token ||
                !string.Equals(token.ContainingNamespace?.ToDisplayString(), "System.Threading", StringComparison.Ordinal))
            {
                continue;
            }

            if (!IsNoneOrDefault(argument.Expression))
            {
                return false;
            }

            tokens++;
        }

        return tokens > 0;
    }

    private static bool IsNoneOrDefault(ExpressionSyntax expression) => expression switch
    {
        LiteralExpressionSyntax literal => literal.IsKind(SyntaxKind.DefaultLiteralExpression),
        DefaultExpressionSyntax => true,
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "None" } member => member.Expression is IdentifierNameSyntax { Identifier.ValueText: "CancellationToken" } or
            MemberAccessExpressionSyntax { Name.Identifier.ValueText: "CancellationToken" },
        _ => false,
    };

    private static bool Names(ExpressionSyntax expression, string receiver) =>
        expression.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(name => string.Equals(name.Identifier.ValueText, receiver, StringComparison.Ordinal));

    /// <summary>Whether <paramref name="states"/> holds a cancel.</summary>
    public static bool AdmitsCancel(int states) => (states & Cancelled) != 0;

    // Why the false side is a union: a property pattern of several checks is true when every check holds, so it is false when any one fails
    // (FDW-6674). A check of another property, or one that is not a true or false constant, can fail in any state, so it makes the false side
    // Any; a pattern that is not a property pattern is read as nothing on either side.
    private static int Pattern(PatternSyntax pattern, bool outcome)
    {
        // Why a null result has no state: `x is null` true, and `x is not null` or `x is { }` false, leave no result at all, so nothing about a
        // success, a failure or a cancel holds there (r322: `if (store is not null && !store.IsSuccess) return ...; return Success(..)`).
        switch (pattern)
        {
            case ConstantPatternSyntax { Expression: LiteralExpressionSyntax nothing } when nothing.IsKind(SyntaxKind.NullLiteralExpression):
                return outcome ? 0 : Any;
            case UnaryPatternSyntax { Pattern: ConstantPatternSyntax { Expression: LiteralExpressionSyntax nothing } } negated
                when negated.IsKind(SyntaxKind.NotPattern) && nothing.IsKind(SyntaxKind.NullLiteralExpression):
                return outcome ? Any : 0;
        }

        if (pattern is not RecursivePatternSyntax { PropertyPatternClause: { } clause })
        {
            return Any;
        }

        var whenTrue = Any;
        var whenFalse = 0;
        foreach (var sub in clause.Subpatterns)
        {
            if (sub.NameColon is { } name &&
                sub.Pattern is ConstantPatternSyntax constant &&
                (constant.Expression.IsKind(SyntaxKind.TrueLiteralExpression) || constant.Expression.IsKind(SyntaxKind.FalseLiteralExpression)))
            {
                var value = constant.Expression.IsKind(SyntaxKind.TrueLiteralExpression);
                whenTrue &= Check(name.Name.Identifier.ValueText, value);
                whenFalse |= Check(name.Name.Identifier.ValueText, !value);
            }
            else
            {
                whenFalse = Any;
            }
        }

        // A property pattern holds only for a result that is there, so with no subpatterns (`x is { }`) its false side is the null result alone.
        return outcome ? whenTrue : whenFalse;
    }

    private static int Check(string property, bool outcome)
    {
        var when = property switch
        {
            "IsSuccess" => Success,
            "IsFailure" or "Error" => Failure,
            "IsCancelled" => Cancelled,
            _ => Any,
        };

        // A union's None (FDW-8212) is a success here; that it is not one says nothing.
        if (string.Equals(property, "IsNone", StringComparison.Ordinal))
            return outcome ? Success : Any;

        return when == Any || outcome ? when : Any & ~when;
    }

    // Why the branch and the arm: the then-branch of an if runs when its condition is true and the else-branch when false; the right operand
    // of a && b runs when a is true, of a || b when a is false; the arms of a conditional expression likewise.
    private static int Enclosing(SyntaxNode child, SyntaxNode parent, string receiver, SemanticModel? model, CancellationToken cancellationToken)
    {
        switch (parent)
        {
            case IfStatementSyntax ifStatement when ReferenceEquals(child, ifStatement.Statement):
                return When(ifStatement.Condition, receiver, true, model, cancellationToken);
            case ElseClauseSyntax { Parent: IfStatementSyntax ifStatement }:
                return When(ifStatement.Condition, receiver, false, model, cancellationToken);
            case BinaryExpressionSyntax both when both.IsKind(SyntaxKind.LogicalAndExpression) && ReferenceEquals(child, both.Right):
                return When(both.Left, receiver, true, model, cancellationToken);
            case BinaryExpressionSyntax either when either.IsKind(SyntaxKind.LogicalOrExpression) && ReferenceEquals(child, either.Right):
                return When(either.Left, receiver, false, model, cancellationToken);
            case ConditionalExpressionSyntax conditional when ReferenceEquals(child, conditional.WhenTrue):
                return When(conditional.Condition, receiver, true, model, cancellationToken);
            case ConditionalExpressionSyntax conditional when ReferenceEquals(child, conditional.WhenFalse):
                return When(conditional.Condition, receiver, false, model, cancellationToken);
            default:
                return Any;
        }
    }

    // Why an earlier if that ends in an exit: the code after it runs only when its condition was false, as ResultGuards reads it.
    // Why the earlier statements are read backwards: the first one that assigns the variable ends what the exits above it can say (FDW-7353).
    private static int PriorExits(
        SyntaxNode child, SyntaxNode parent, string receiver, SemanticModel? model, CancellationToken cancellationToken, out StatementSyntax? reassigning)
    {
        reassigning = null;
        if (child is not StatementSyntax statement || parent is not BlockSyntax block)
        {
            return Any;
        }

        var states = Any;
        for (var index = block.Statements.IndexOf(statement) - 1; index >= 0; index--)
        {
            var sibling = block.Statements[index];
            if (Assigns(sibling, receiver))
            {
                reassigning = sibling;
                break;
            }

            if (sibling is IfStatementSyntax ifStatement && ResultGuards.EndsInExit(ifStatement.Statement))
            {
                states &= When(ifStatement.Condition, receiver, false, model, cancellationToken);
            }
        }

        return states;
    }

    // The states of the variable where a statement falls through, as a pair: the states a path that assigned it leaves (Assigned), and the mask
    // applied to the states it held before the statement on a path that did not assign it (Carried). A path that leaves (return, throw, break,
    // continue) falls through nowhere and adds nothing. A statement the reading does not take apart (a loop, a try, a switch) that assigns the
    // variable leaves every state; one that does not assign it carries what came in, as if it checked nothing.
    private static (int Assigned, int Carried) Flow(
        StatementSyntax statement, string receiver, (int Assigned, int Carried) value, SemanticModel? model, CancellationToken cancellationToken)
    {
        if (value is (0, 0))
        {
            return value;
        }

        switch (statement)
        {
            case BlockSyntax block:
                foreach (var inner in block.Statements)
                {
                    value = Flow(inner, receiver, value, model, cancellationToken);
                }

                return value;
            case IfStatementSyntax ifStatement:
            {
                var whenTrue = When(ifStatement.Condition, receiver, true, model, cancellationToken);
                var whenFalse = When(ifStatement.Condition, receiver, false, model, cancellationToken);
                var then = Flow(ifStatement.Statement, receiver, (value.Assigned & whenTrue, value.Carried & whenTrue), model, cancellationToken);
                (int Assigned, int Carried) otherwise = ifStatement.Else is { } elseClause
                    ? Flow(elseClause.Statement, receiver, (value.Assigned & whenFalse, value.Carried & whenFalse), model, cancellationToken)
                    : (value.Assigned & whenFalse, value.Carried & whenFalse);
                return (then.Assigned | otherwise.Assigned, then.Carried | otherwise.Carried);
            }

            case ReturnStatementSyntax or ThrowStatementSyntax or BreakStatementSyntax or ContinueStatementSyntax or GotoStatementSyntax:
                return (0, 0);
            default:
                return Assigns(statement, receiver) ? (Any, 0) : value;
        }
    }

    private static bool LoopReassigns(SyntaxNode child, SyntaxNode parent, string receiver) => parent switch
    {
        WhileStatementSyntax loop when ReferenceEquals(child, loop.Statement) => Assigns(loop.Statement, receiver),
        DoStatementSyntax loop when ReferenceEquals(child, loop.Statement) => Assigns(loop.Statement, receiver),
        ForEachStatementSyntax loop when ReferenceEquals(child, loop.Statement) => Assigns(loop.Statement, receiver),
        ForStatementSyntax loop when ReferenceEquals(child, loop.Statement) =>
            Assigns(loop.Statement, receiver) || loop.Incrementors.Any(incrementor => Assigns(incrementor, receiver)),
        _ => false,
    };

    /// <summary>
    /// Whether <paramref name="node"/> assigns the variable <paramref name="key"/>: a plain or compound assignment, one element of a
    /// deconstruction, or an out or ref argument, leaving out the bodies of lambdas and local functions, as ResultDealing reads a statement
    /// (FDW-7349, FDW-7353).
    /// </summary>
    internal static bool Assigns(SyntaxNode node, string key)
    {
        foreach (var inner in ResultDealing.Walk(node))
        {
            switch (inner)
            {
                case AssignmentExpressionSyntax assignment when IsTarget(assignment.Left, key):
                case ArgumentSyntax { RefKindKeyword.RawKind: (int)SyntaxKind.OutKeyword or (int)SyntaxKind.RefKeyword } argument
                    when string.Equals(ResultGuards.Key(argument.Expression), key, StringComparison.Ordinal):
                    return true;
            }
        }

        return false;
    }

    private static bool IsTarget(ExpressionSyntax left, string key)
    {
        if (left is TupleExpressionSyntax tuple)
        {
            foreach (var element in tuple.Arguments)
            {
                if (IsTarget(element.Expression, key))
                {
                    return true;
                }
            }

            return false;
        }

        return string.Equals(ResultGuards.Key(left), key, StringComparison.Ordinal);
    }
}

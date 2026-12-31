using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Fdw.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Fdw.CodeFixes;

/// <summary>
/// The check and the value reads of a <c>Result&lt;T&gt;</c> move together (FDW-8212, FDW-8772): the <c>x.IsSuccess</c> that guards the reads becomes
/// <c>x.HasSucceeded(out var v)</c>, and each <c>x.Value</c> it guards becomes <c>v</c>.
/// </summary>
/// <remarks>
/// <para>
/// Why HasSucceeded and not IsSuccess: IsSuccess is false for a None, and HasSucceeded is true for a None exactly where the value's type can hold
/// null, so code that reads a value which may be null still gets there.
/// </para>
/// <para>
/// Why every read must move with its guard: <c>x.Value</c> is the union's case, not the value. Most such reads fail to compile, but
/// <c>x.Value is null</c> compiles and is always false. The move is worked out for the whole variable, whichever of its reads is reported, so Fix All
/// writes one plan per variable. A read is the guard's when <see cref="ResultStateGuards"/> says only a success reaches it, or when a test asserts the
/// check in a statement of its own before it (<see cref="Asserted"/>), it comes after the variable's check, it lies in that check's scope, and the
/// variable is never assigned. The check is the variable's IsSuccess check or, with none, its one IsFailure no cancel reaches, which is written
/// <c>!x.HasSucceeded(out var v)</c>. A variable with several IsSuccess checks moves on the last that comes before its reads and is always evaluated
/// (<see cref="Latest"/>); the others stay <c>x.IsSuccess</c>. The value is named by <see cref="ValueName"/>, or <c>xValue</c> when the method
/// already holds that name. Anything else (a read no check guards, a reassigned variable, a read out of scope, both names taken) leaves the
/// variable's reads and checks as they are, still reported, for a person.
/// </para>
/// </remarks>
internal static class ValueReadMove
{
    private const string Check = "IsSuccess";
    private const string Read = "Value";
    private const string Failed = "IsFailure";

    /// <summary>Works out the move of the variable a reported name reads.</summary>
    /// <param name="node">The reported node.</param>
    /// <param name="model">The semantic model of its document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The nodes to replace and how; <see langword="null"/> when the node is not such a read, or its variable is left for a person.</returns>
    public static IReadOnlyList<(SyntaxNode Node, Func<SyntaxNode, SyntaxNode> Rewrite)>? For(SyntaxNode node, SemanticModel model, CancellationToken cancellationToken)
    {
        return (node is MemberAccessExpressionSyntax whole ? whole.Name : node) is
                   SimpleNameSyntax { Parent: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax receiver } access } name &&
               access.Name == name &&
               (Named(access, Check) || Named(access, Read)) &&
               model.GetSymbolInfo(receiver, cancellationToken).Symbol is { } variable
            ? Plan(variable, model, cancellationToken)
            : null;
    }

    private static List<(SyntaxNode Node, Func<SyntaxNode, SyntaxNode> Rewrite)>? Plan(ISymbol variable, SemanticModel model, CancellationToken cancellationToken)
    {
        if (DeclaredType(variable) is not { } type ||
            !ValueUnion.Is(type, model.Compilation) ||
            Container(variable, model, cancellationToken) is not { } container)
        {
            return null;
        }

        var key = variable.Name;
        var accesses = container.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
            .Where(candidate => (Named(candidate, Check) || Named(candidate, Read)) &&
                                SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(candidate.Expression, cancellationToken).Symbol, variable))
            .ToList();

        // Why a receiver that is not the bare name leaves the variable: a field read as this._field is not the text the guards are read by, and
        // the rewrite writes the bare name.
        if (accesses.Any(candidate => candidate.Expression is not IdentifierNameSyntax))
        {
            return null;
        }

        var checks = accesses.Where(candidate => Named(candidate, Check)).ToList();
        var reads = accesses.Where(candidate => Named(candidate, Read)).ToList();
        var asserted = checks.Where(Asserted).ToList();

        // Why an IsFailure no cancel reaches is a check (FDW-8772): with the cancel ruled out it answers what !IsSuccess answers, so the 2.0 shape
        // `if (x.IsCancelled) return ...; if (x.IsFailure || x.Value is null) return ...;` moves as `!x.HasSucceeded(out var v) || v is null`, which
        // takes the same branch for every case, a None included. One a cancel can still reach is no check: its reads stay reported, a cancel that
        // passes as a success, which is FDW070's question and a person's.
        var failed = container.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
            .Where(candidate => Named(candidate, Failed) && candidate.Expression is IdentifierNameSyntax &&
                                SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(candidate.Expression, cancellationToken).Symbol, variable) &&
                                !ResultStateGuards.AdmitsCancel(ResultStateGuards.At(candidate, key, model, cancellationToken)))
            .ToList();
        var guarded = reads.Where(read => ResultStateGuards.At(read, key, model, cancellationToken) == ResultStateGuards.Success ||
                                          asserted.Any(check => Scope(check) is { } scope && read.SpanStart >= check.Span.End && scope.Span.Contains(read.Span)))
            .ToList();

        // Why one unguarded read leaves the whole variable: what was meant there is a person's to say, and the read stays reported.
        if (guarded.Count == 0 || guarded.Count != reads.Count || Unhandled(container, variable, model, cancellationToken))
        {
            return null;
        }

        if (Guard(checks, failed, guarded) is not { } guard ||
            Assigned(container, variable, model, cancellationToken))
        {
            return null;
        }

        if (Scope(guard) is not { } scope || guarded.Any(read => read.SpanStart < guard.Span.End || !scope.Span.Contains(read.Span)))
        {
            return null;
        }

        // Why a second name: such a read often kept the value in a local of the name the first gives (`var setting = settingResult.Value;`), and 53
        // of the 149 files FDW082's first pass left were only that (FDW-8772).
        if (new[] { ValueName(key), key + Read }.FirstOrDefault(name => !Taken(name, guard, scope, model)) is not { } value)
        {
            return null;
        }

        var moves = new List<(SyntaxNode Node, Func<SyntaxNode, SyntaxNode> Rewrite)>();
        if (checks.Contains(guard))
        {
            moves.Add((guard, current => Succeeded(current, key, "var " + value)));
        }
        else if (guard.Parent is PrefixUnaryExpressionSyntax negated && negated.IsKind(SyntaxKind.LogicalNotExpression))
        {
            moves.Add((negated, current => Succeeded(current, key, "var " + value)));
        }
        else
        {
            var enclosed = guard.Parent is MemberAccessExpressionSyntax or ConditionalAccessExpressionSyntax or ElementAccessExpressionSyntax or PostfixUnaryExpressionSyntax;
            moves.Add((guard, current => NotSucceeded(current, key, "var " + value, enclosed)));
        }

        moves.AddRange(guarded.Select(read => ((SyntaxNode)read, (Func<SyntaxNode, SyntaxNode>)(current => SyntaxFactory.IdentifierName(value).WithTriviaFrom(current)))));
        return moves;
    }

    // Uses the move does not rewrite: the variable as a conditional access's receiver (x?.Value), or as the subject of a recursive pattern
    // (x is { IsSuccess: true }). Any of them leaves the whole variable (DR-12556).
    private static bool Unhandled(SyntaxNode container, ISymbol variable, SemanticModel model, CancellationToken cancellationToken) =>
        container.DescendantNodes().OfType<IdentifierNameSyntax>().Any(name =>
            Used(name.Parent is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } qualified && qualified.Name == name ? qualified : name) &&
            SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(name, cancellationToken).Symbol, variable));

    private static bool Used(ExpressionSyntax use) => use.Parent switch
    {
        ConditionalAccessExpressionSyntax conditional => conditional.Expression == use && ReadsFirst(conditional.WhenNotNull),
        IsPatternExpressionSyntax pattern => pattern.Expression == use && pattern.Pattern.DescendantNodesAndSelf().OfType<RecursivePatternSyntax>().Any(),
        SwitchExpressionSyntax switched => switched.GoverningExpression == use,
        SwitchStatementSyntax switched => switched.Expression == use,
        _ => false,
    };

    // Why a test's assertion is a guard (FDW-8772): `x.IsSuccess.ShouldBeTrue();` (Shouldly) and `Assert.True(x.IsSuccess);` (xUnit) throw unless
    // the check holds, so every read after them in their block sees a success, as one under `if (x.IsSuccess)` does. Only a statement of its own
    // counts, whose `out var` the language scopes to that block (Scope). Read by name, as those libraries spell them; most such reads follow
    // `x.IsSuccess.ShouldBeTrue();`.
    private static bool Asserted(MemberAccessExpressionSyntax check) => check.Parent switch
    {
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ShouldBeTrue", Parent: InvocationExpressionSyntax { Parent: ExpressionStatementSyntax } } should =>
            should.Expression == check,
        ArgumentSyntax
        {
            Parent: ArgumentListSyntax
            {
                Parent: InvocationExpressionSyntax
                {
                    Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "True", Expression: IdentifierNameSyntax { Identifier.ValueText: "Assert" } },
                    Parent: ExpressionStatementSyntax,
                },
            } list,
        } argument => list.Arguments[0] == argument,
        _ => false,
    };

    private static bool Named(MemberAccessExpressionSyntax access, string member) =>
        string.Equals(access.Name.Identifier.ValueText, member, StringComparison.Ordinal);

    private static ExpressionSyntax Succeeded(SyntaxNode current, string key, string target) =>
        SyntaxFactory.ParseExpression(key + ".HasSucceeded(out " + target + ")").WithTriviaFrom(current);

    // `!x.HasSucceeded(out var v)` in place of `x.IsFailure`, in parentheses where the check was a receiver or a postfix operator's operand. Whether
    // it was is read from the original node: the node a rewrite is handed has no parent.
    private static ExpressionSyntax NotSucceeded(SyntaxNode current, string key, string target, bool enclosed) =>
        SyntaxFactory.ParseExpression(enclosed ? "(!" + key + ".HasSucceeded(out " + target + "))" : "!" + key + ".HasSucceeded(out " + target + ")")
            .WithTriviaFrom(current);

    private static ITypeSymbol? DeclaredType(ISymbol variable) => variable switch
    {
        ILocalSymbol local => local.Type,
        IParameterSymbol parameter => parameter.Type,
        IFieldSymbol field => field.Type,
        _ => null,
    };

    // Where every read and check of the variable is: the member, local function or lambda a local or parameter is declared in; the type a field
    // is declared in, whose every member can read it; the compilation unit for a local of a top-level statement, which the next statements read
    // (DR-12556). A field's reads in another part of a partial type are beyond it.
    // A declaration in another syntax tree (another part of a partial type, a base class) has no container here: this document's model cannot read
    // that tree's nodes, so the variable is not planned and its reads stay reported (DR-12559).
    private static SyntaxNode? Container(ISymbol variable, SemanticModel model, CancellationToken cancellationToken)
    {
        var declared = variable.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellationToken);
        if (declared is null || declared.SyntaxTree != model.SyntaxTree)
        {
            return null;
        }

        if (variable is IFieldSymbol)
        {
            return declared.FirstAncestorOrSelf<BaseTypeDeclarationSyntax>();
        }

        var holder = declared.Ancestors()
            .FirstOrDefault(ancestor => ancestor is MemberDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax);
        return holder is GlobalStatementSyntax ? holder.Parent : holder;
    }

    private static bool Assigned(SyntaxNode container, ISymbol variable, SemanticModel model, CancellationToken cancellationToken) =>
        container.DescendantNodes().Any(node => node switch
        {
            AssignmentExpressionSyntax assignment => Targets(assignment.Left).Any(target => Binds(target, variable, model, cancellationToken)),
            ArgumentSyntax { RefKindKeyword.RawKind: not 0 } argument => Binds(argument.Expression, variable, model, cancellationToken),
            _ => false,
        });

    // The targets of an assignment: itself, or each element of a tuple it deconstructs into, `(x, y) = ...` (DR-12561), as ResultStateGuards.IsTarget
    // reads them.
    private static IEnumerable<ExpressionSyntax> Targets(ExpressionSyntax left) => left is TupleExpressionSyntax tuple
        ? tuple.Arguments.SelectMany(argument => Targets(argument.Expression))
        : [left];

    // Any target that binds to the variable: `x = ...` and `this._x = ...` alike (DR-12559).
    private static bool Binds(ExpressionSyntax expression, ISymbol variable, SemanticModel model, CancellationToken cancellationToken) =>
        SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(expression, cancellationToken).Symbol, variable);

    // Whether a conditional access's first binding is IsSuccess or Value (DR-12584).
    private static bool ReadsFirst(ExpressionSyntax whenNotNull) =>
        whenNotNull.DescendantNodesAndSelf().OfType<MemberBindingExpressionSyntax>().FirstOrDefault() is { } first &&
        (string.Equals(first.Name.Identifier.ValueText, Check, StringComparison.Ordinal) ||
         string.Equals(first.Name.Identifier.ValueText, Read, StringComparison.Ordinal));

    // Why an IsFailure is the guard only when no IsSuccess check is: an IsFailure besides an IsSuccess check stays as it is, which the union answers.
    // Why one of several IsSuccess checks (FDW-8772): `if (!x.IsSuccess || x.Value is not { } v) return x.IsSuccess ? ...` checks twice.
    private static MemberAccessExpressionSyntax? Guard(
        List<MemberAccessExpressionSyntax> checks, List<MemberAccessExpressionSyntax> failed, List<MemberAccessExpressionSyntax> guarded) =>
        checks.Count switch
        {
            0 => failed.Count == 1 ? failed[0] : null,
            1 => checks[0],
            _ => Latest(checks, guarded),
        };

    // The check a variable's reads move on when it has several: the last that ends before the first read and is evaluated whenever its
    // statement is, so the variable it declares is assigned at every read. One on the right of &&, || or ??, in a branch of ?:, or after ?. may
    // not be evaluated, and its variable would be unassigned (CS0165).
    private static MemberAccessExpressionSyntax? Latest(List<MemberAccessExpressionSyntax> checks, List<MemberAccessExpressionSyntax> guarded) =>
        checks.Where(check => check.Span.End <= guarded.Min(read => read.SpanStart) && Evaluated(check))
            .OrderBy(check => check.SpanStart)
            .LastOrDefault();

    private static bool Evaluated(SyntaxNode check)
    {
        for (var node = check; node.Parent is { } parent && parent is not (StatementSyntax or AnonymousFunctionExpressionSyntax or ArrowExpressionClauseSyntax); node = parent)
        {
            if ((parent is BinaryExpressionSyntax binary && binary.Right == node &&
                 (binary.IsKind(SyntaxKind.LogicalAndExpression) || binary.IsKind(SyntaxKind.LogicalOrExpression) || binary.IsKind(SyntaxKind.CoalesceExpression))) ||
                (parent is ConditionalExpressionSyntax conditional && conditional.Condition != node) ||
                (parent is ConditionalAccessExpressionSyntax access && access.WhenNotNull == node))
            {
                return false;
            }
        }

        return true;
    }

    // Where a variable declared in the check is in scope: a lambda's or an arrow's body; the block around an if whose condition holds the check, or
    // around an expression or declaration statement; any other statement alone. Smaller than the language allows in places, never larger. A check
    // in none of them (a field's initializer) has no scope the move reads, and its variable is left for a person.
    private static SyntaxNode? Scope(SyntaxNode check)
    {
        var holder = check.Ancestors().FirstOrDefault(ancestor => ancestor is StatementSyntax or AnonymousFunctionExpressionSyntax or ArrowExpressionClauseSyntax);
        if (holder is null)
        {
            return null;
        }

        if (holder is not StatementSyntax statement)
        {
            return holder;
        }

        var leaks = statement is IfStatementSyntax conditional
            ? conditional.Condition.Span.Contains(check.Span)
            : statement is ExpressionStatementSyntax or LocalDeclarationStatementSyntax;
        return leaks && statement.Parent is BlockSyntax or SwitchSectionSyntax ? statement.Parent : statement;
    }

    // The value's name: the variable's without "Result" (userResult gives user), else the variable's with "Value"; never a keyword.
    private static string ValueName(string key)
    {
        var stripped = key.Length > "Result".Length && key.EndsWith("Result", StringComparison.Ordinal) ? key.Substring(0, key.Length - "Result".Length) : null;
        return stripped is not null && SyntaxFacts.GetKeywordKind(stripped) == SyntaxKind.None && SyntaxFacts.GetContextualKeywordKind(stripped) == SyntaxKind.None
            ? stripped
            : key + Read;
    }

    private static bool Taken(string value, SyntaxNode guard, SyntaxNode scope, SemanticModel model) =>
        model.LookupSymbols(guard.SpanStart, name: value).Any() ||
        scope.DescendantNodes().Any(node => node switch
        {
            VariableDeclaratorSyntax declarator => string.Equals(declarator.Identifier.ValueText, value, StringComparison.Ordinal),
            SingleVariableDesignationSyntax designation => string.Equals(designation.Identifier.ValueText, value, StringComparison.Ordinal),
            ParameterSyntax parameter => string.Equals(parameter.Identifier.ValueText, value, StringComparison.Ordinal),
            ForEachStatementSyntax loop => string.Equals(loop.Identifier.ValueText, value, StringComparison.Ordinal),
            CatchDeclarationSyntax caught => string.Equals(caught.Identifier.ValueText, value, StringComparison.Ordinal),
            LocalFunctionStatementSyntax function => string.Equals(function.Identifier.ValueText, value, StringComparison.Ordinal),
            _ => false,
        });
}

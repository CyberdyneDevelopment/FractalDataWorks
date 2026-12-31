using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// FDW076 (FDW-7915): a member that states <c>[AnswersNoCancel]</c> must not be able to return a caller's cancel, since FDW074 and FDW075 trust the
/// statement (ResultStateGuards.AnswersNoCancel).
/// </summary>
/// <remarks>
/// <para>Two things are reported on such a member:</para>
/// <list type="bullet">
/// <item><description>A CancellationToken parameter handed to a call in its body (outside lambdas and local functions): a member that runs to the end
/// has no use for the caller's token, and a call given it can answer a cancel. CancellationToken.None, default and a token the member makes are
/// fine.</description></item>
/// <item><description>A result it returns that it cannot vouch for. Each return is taken apart into the results it can be (the arms of a conditional,
/// through await, ConfigureAwait and Task.FromResult), and each must be a new success or failure, the result of a member that states
/// <c>[AnswersNoCancel]</c>, the result of a call that ran on None with no result handed in (ResultStateGuards.RunsToTheEnd, the reading FDW-7870
/// agreed), a local assigned once from one of those calls, or a PassUp, WithoutValue or WithDetails of one of those. A parameter, a field, Cancelled and a
/// call to a member that states nothing are not.</description></item>
/// </list>
/// <para>The readers are ResultStateGuards' and HandedCancel's own, so the statement and the reading that trusts it cannot drift apart. There is
/// no code fix: the author removes the attribute or makes the member run to the end.</para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AnswersNoCancelUnprovenAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic id.</summary>
    public const string DiagnosticId = "FDW076";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "A member that states [AnswersNoCancel] can return a cancel",
        "{0}",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: false,
        description: "[AnswersNoCancel] states that a member's result is never a cancel, and FDW074 and FDW075 read its results that way. The member must not hand a token it received on, and every result it returns must be a Success or a Failure, the result of a member that states [AnswersNoCancel], or the result of a call that ran on CancellationToken.None with no result handed in.");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.MethodDeclaration);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var declaration = (MethodDeclarationSyntax)context.Node;

        // Why the attribute's text is read first: only a member that carries the attribute is read, and most members carry none.
        if (!declaration.AttributeLists.SelectMany(list => list.Attributes).Any(StatesItByName) ||
            context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not { } method ||
            !ResultStateGuards.StatesNoCancel(method))
        {
            return;
        }

        ReportTokensHandedOn(context, declaration, method);

        var symbols = ResultCodeSymbols.For(context.SemanticModel.Compilation);
        foreach (var returned in ResultDealing.ReturnedExpressions(declaration))
        {
            foreach (var leaf in HandedCancel.Leaves(returned))
            {
                if (!Vouched(leaf, context.SemanticModel, symbols, context.CancellationToken))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        Rule,
                        leaf.GetLocation(),
                        "'" + method.Name + "' states [AnswersNoCancel] but cannot vouch for this result: return a Success or a Failure, the result of a member that states [AnswersNoCancel], or the result of a call run on CancellationToken.None with no result handed in, or remove the attribute"));
                }
            }
        }
    }

    private static bool StatesItByName(AttributeSyntax attribute)
    {
        var name = attribute.Name is QualifiedNameSyntax qualified ? qualified.Right.Identifier.ValueText : attribute.Name.ToString();
        return string.Equals(name, "AnswersNoCancel", StringComparison.Ordinal) || string.Equals(name, "AnswersNoCancelAttribute", StringComparison.Ordinal);
    }

    private static void ReportTokensHandedOn(SyntaxNodeAnalysisContext context, MethodDeclarationSyntax declaration, IMethodSymbol method)
    {
        var tokens = new HashSet<string>(
            method.Parameters.Where(parameter => IsCancellationToken(parameter.Type)).Select(parameter => parameter.Name),
            StringComparer.Ordinal);
        if (tokens.Count == 0 || ((SyntaxNode?)declaration.Body ?? declaration.ExpressionBody) is not { } body)
        {
            return;
        }

        foreach (var node in ResultDealing.Walk(body))
        {
            if (node is ArgumentSyntax { Expression: IdentifierNameSyntax handed } && tokens.Contains(handed.Identifier.ValueText))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rule,
                    handed.GetLocation(),
                    "'" + method.Name + "' states [AnswersNoCancel] but hands the caller's token '" + handed.Identifier.ValueText +
                    "' on here, so the call can answer a cancel: run it on CancellationToken.None, or remove the attribute"));
            }
        }
    }

    private static bool IsCancellationToken(ITypeSymbol type) =>
        type is { Name: "CancellationToken" } && string.Equals(type.ContainingNamespace?.ToDisplayString(), "System.Threading", StringComparison.Ordinal);

    private static bool Vouched(ExpressionSyntax leaf, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        switch (leaf)
        {
            case IdentifierNameSyntax local:
                return ResultStateGuards.AnswersNoCancel(leaf, local.Identifier.ValueText, model, cancellationToken);
            case InvocationExpressionSyntax call:
                if (CancelRebuild.IsNewSuccess(call, model, symbols, cancellationToken) || CancelRebuild.IsNewFailure(call, model, symbols, cancellationToken))
                {
                    return true;
                }

                // A conversion keeps what it converts: PassUp and WithoutValue of a vouched result (FDW-8212), WithDetails (FDW-8864) and As (FDW-8863).
                if (call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "PassUp" or "WithoutValue" or "WithDetails" or "As", Expression: { } converted })
                {
                    return HandedCancel.Leaves(converted).All(inner => Vouched(inner, model, symbols, cancellationToken));
                }

                return model.GetSymbolInfo(call, cancellationToken).Symbol is IMethodSymbol called &&
                       (ResultStateGuards.StatesNoCancel(called) || ResultStateGuards.RunsToTheEnd(call, model, cancellationToken));
            default:
                return false;
        }
    }
}

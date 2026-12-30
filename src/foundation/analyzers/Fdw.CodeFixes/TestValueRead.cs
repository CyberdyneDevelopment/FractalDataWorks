using System;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.CodeFixes;

/// <summary>
/// A test's <c>Value</c> read on a union <c>Result&lt;T&gt;</c> that no check of the result guards becomes <c>ShouldHaveSucceeded()</c> (FDW-8772):
/// <c>sut.Read().Value.ShouldBe(1)</c> becomes <c>sut.Read().ShouldHaveSucceeded().ShouldBe(1)</c>, which asserts the success and gives its value.
/// </summary>
/// <remarks>
/// <para>
/// Why: a test that reads the payload with no check before it expects a success. <c>ShouldHaveSucceeded</c> (tests/Shared/ResultShouldExtensions.cs) fails the test at that place and says why.
/// </para>
/// <para>
/// It acts only where the compilation declares <c>Fdw.Results.Testing.ResultShouldExtensions</c>, which tests/Directory.Build.props compiles
/// into the test projects, so production code is never written this way. It leaves for a person a read on a variable the code checks in any way
/// (IsSuccess, IsFailure, IsCancelled, HasSucceeded), whose guard <see cref="ValueReadMove"/> moves or a person reads, and a read that expects
/// no success (<c>is null</c>, <c>== null</c>, <c>ShouldBeNull()</c>), which asked for a failure's null.
/// </para>
/// </remarks>
internal static class TestValueRead
{
    private const string Helper = "ShouldHaveSucceeded";

    private static readonly string[] Checks = ["IsSuccess", "IsFailure", "IsCancelled", "HasSucceeded"];

    /// <summary>Works out the rewrite of a reported read.</summary>
    /// <param name="node">The reported node: the whole <c>x.Value</c>.</param>
    /// <param name="model">The semantic model of its document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The read and its rewrite; null when the read is not one this move takes.</returns>
    public static (SyntaxNode Node, Func<SyntaxNode, SyntaxNode> Rewrite)? For(SyntaxNode node, SemanticModel model, CancellationToken cancellationToken)
    {
        if (node is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Value" } read ||
            model.Compilation.GetTypeByMetadataName("Fdw.Results.Testing.ResultShouldExtensions") is null ||
            !ValueUnion.Is(model.GetTypeInfo(read.Expression, cancellationToken).Type, model.Compilation) ||
            ExpectsNoSuccess(read) ||
            Checked(read, model, cancellationToken))
        {
            return null;
        }

        return (read, current => current is MemberAccessExpressionSyntax rewritten
            ? SyntaxFactory.InvocationExpression(rewritten.WithName(SyntaxFactory.IdentifierName(Helper))).WithTriviaFrom(current)
            : current);
    }

    // Whether the read asks for a failure's null: `x.Value is null`, `x.Value == null`, `x.Value.ShouldBeNull()`, through a `!`.
    private static bool ExpectsNoSuccess(ExpressionSyntax read)
    {
        var use = read.Parent is PostfixUnaryExpressionSyntax suppressed && suppressed.IsKind(SyntaxKind.SuppressNullableWarningExpression) ? suppressed : read;
        return use.Parent switch
        {
            IsPatternExpressionSyntax { Pattern: ConstantPatternSyntax { Expression: LiteralExpressionSyntax literal } } =>
                literal.IsKind(SyntaxKind.NullLiteralExpression),
            BinaryExpressionSyntax compared when compared.IsKind(SyntaxKind.EqualsExpression) =>
                compared.Left.IsKind(SyntaxKind.NullLiteralExpression) || compared.Right.IsKind(SyntaxKind.NullLiteralExpression),
            MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ShouldBeNull" } => true,
            _ => false,
        };
    }

    // Whether the read's variable is checked anywhere in the member that holds it: then its guard is ValueReadMove's or a person's.
    private static bool Checked(MemberAccessExpressionSyntax read, SemanticModel model, CancellationToken cancellationToken) =>
        read.Expression is IdentifierNameSyntax receiver &&
        model.GetSymbolInfo(receiver, cancellationToken).Symbol is ILocalSymbol or IParameterSymbol &&
        model.GetSymbolInfo(receiver, cancellationToken).Symbol is { } variable &&
        read.Ancestors().FirstOrDefault(ancestor => ancestor is MemberDeclarationSyntax or LocalFunctionStatementSyntax) is { } member &&
        member.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Any(access =>
            Checks.Contains(access.Name.Identifier.ValueText, StringComparer.Ordinal) &&
            SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(access.Expression, cancellationToken).Symbol, variable));
}

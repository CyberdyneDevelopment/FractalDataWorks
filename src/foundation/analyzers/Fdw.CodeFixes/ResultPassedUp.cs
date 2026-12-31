using System.Threading;
using Fdw.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace Fdw.CodeFixes;

/// <summary>
/// How a received result is written where another result type is wanted, so its failure or its cancel goes up whole (FDW-10065): as it is where it
/// converts, <c>x.PassUp&lt;T&gt;()</c> for a <c>Result&lt;T&gt;</c>, <c>x.WithoutValue()</c> for a <c>Result</c>.
/// </summary>
internal static class ResultPassedUp
{
    /// <summary>
    /// The statement that passes a failure or a cancel of <paramref name="received"/> up, <c>if (x.IsFailure || x.IsCancelled) { return x; }</c>. It is
    /// false for a success and for a None, which the code goes on with.
    /// </summary>
    /// <param name="received">The received result's name.</param>
    /// <param name="type">Its type: a <c>Result</c> or a <c>Result&lt;T&gt;</c>.</param>
    /// <param name="at">The node whose function the statement is written in.</param>
    /// <param name="model">The semantic model of its document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The statement; <see langword="null"/> when the function answers no result, or the type holds no success to go on with.</returns>
    public static StatementSyntax? Statement(string received, ITypeSymbol? type, SyntaxNode at, SemanticModel model, CancellationToken cancellationToken) =>
        type is { Name: "Result" } && As(received, type, ReturnedAt(at, model, cancellationToken), model, at.SpanStart) is { } passedUp
            ? SyntaxFactory.IfStatement(
                    SyntaxFactory.ParseExpression(received + ".IsFailure || " + received + ".IsCancelled"),
                    SyntaxFactory.Block(SyntaxFactory.ReturnStatement(SyntaxFactory.ParseExpression(passedUp))))
                .WithAdditionalAnnotations(Formatter.Annotation)
            : null;

    /// <summary>Writes <paramref name="received"/> as a <paramref name="wanted"/>.</summary>
    /// <param name="received">The received result's expression, as the code writes it.</param>
    /// <param name="type">The received result's type.</param>
    /// <param name="wanted">The result type wanted.</param>
    /// <param name="model">The semantic model of its document.</param>
    /// <param name="position">Where it is written, for the shortest form of the type argument.</param>
    /// <returns>The expression; <see langword="null"/> when none of the three forms gives the type wanted.</returns>
    public static string? As(string received, ITypeSymbol? type, ITypeSymbol? wanted, SemanticModel model, int position)
    {
        if (type is null || wanted is null)
        {
            return null;
        }

        if (model.Compilation.ClassifyConversion(type, wanted).IsImplicit)
        {
            return received;
        }

        if (ValueUnion.Is(wanted, model.Compilation))
        {
            return received + ".PassUp<" + ((INamedTypeSymbol)wanted).TypeArguments[0].ToMinimalDisplayString(model, position) + ">()";
        }

        return ValueUnion.Is(type, model.Compilation) &&
               SymbolEqualityComparer.Default.Equals(wanted, model.Compilation.GetTypeByMetadataName("Fdw.Results.Result"))
            ? received + ".WithoutValue()"
            : null;
    }

    /// <summary>
    /// The text that means <c>Fdw.Results.Failure</c> at <paramref name="position"/>: the short name, or the full one where a member, another type or a
    /// missing import gives the short name another meaning or none (FDW-8802).
    /// </summary>
    /// <param name="model">The semantic model of the document.</param>
    /// <param name="position">Where the text is written.</param>
    /// <returns>The text.</returns>
    public static string Failure(SemanticModel model, int position) =>
        model.Compilation.GetTypeByMetadataName("Fdw.Results.Failure") is { } failure &&
        SymbolEqualityComparer.Default.Equals(
            model.GetSpeculativeSymbolInfo(position, SyntaxFactory.IdentifierName(nameof(Failure)), SpeculativeBindingOption.BindAsExpression).Symbol, failure)
            ? nameof(Failure)
            : "global::Fdw.Results.Failure";

    /// <summary>
    /// The result type a <c>return</c> at <paramref name="node"/> answers: that of the lambda, local function or method around it, unwrapped from the
    /// task of an async one.
    /// </summary>
    /// <param name="node">A node of the function.</param>
    /// <param name="model">The semantic model of its document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The type; <see langword="null"/> when a return there answers no result.</returns>
    public static ITypeSymbol? ReturnedAt(SyntaxNode node, SemanticModel model, CancellationToken cancellationToken)
    {
        foreach (var ancestor in node.Ancestors())
        {
            var function = ancestor switch
            {
                AnonymousFunctionExpressionSyntax lambda => model.GetSymbolInfo(lambda, cancellationToken).Symbol as IMethodSymbol,
                LocalFunctionStatementSyntax or BaseMethodDeclarationSyntax or AccessorDeclarationSyntax =>
                    model.GetDeclaredSymbol(ancestor, cancellationToken) as IMethodSymbol,
                _ => null,
            };

            if (ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax or AccessorDeclarationSyntax)
            {
                var symbols = ResultCodeSymbols.For(model.Compilation);
                var returned = function is { IsAsync: true } ? symbols.Unwrap(function.ReturnType) : function?.ReturnType;
                return returned is not null && SymbolEqualityComparer.Default.Equals(returned, symbols.Unwrap(returned)) && symbols.IsUnion(returned)
                    ? returned
                    : null;
            }
        }

        return null;
    }
}

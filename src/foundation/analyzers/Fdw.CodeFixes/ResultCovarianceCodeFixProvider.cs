using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.CodeFixes;

/// <summary>
/// Writes the conversion a result union does not make by itself (FDW-8212): a <c>Result&lt;T&gt;</c> is not a <c>Result</c>, and a <c>Result&lt;D&gt;</c>
/// is not a <c>Result&lt;B&gt;</c> for a D that is a B, so each such place is a compile error at the expression. A port from 1.x, whose interfaces
/// made both conversions, meets them by the hundred. This fixes it: <c>.WithoutValue()</c> where a <c>Result</c> is wanted, <c>.As&lt;D, B&gt;()</c> where a
/// <c>Result&lt;B&gt;</c> is wanted and D converts to B by reference.
/// <para>
/// A third shape: <c>Task.FromResult(Failure.From(...))</c> infers <c>Task&lt;Failure&gt;</c>, the case's own type, which
/// no conversion takes to <c>Task&lt;Result&lt;T&gt;&gt;</c>. A call to a generic method with one inferred type parameter, whose result is
/// <c>G&lt;case&gt;</c> where <c>G&lt;union&gt;</c> is wanted (a <c>Result</c>, a <c>Result&lt;T&gt;</c> or an <c>Unsuccessful</c> the case converts to),
/// gets that type argument written: <c>Task.FromResult&lt;Result&lt;T&gt;&gt;(Failure.From(...))</c>.
/// </para>
/// </summary>
/// <remarks>
/// It fixes the compiler's errors, so it sees the final types. An error it cannot fix (another type, a value conversion) has no
/// fix and stays for a person; every one is a compile error, so none passes unseen.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ResultCovarianceCodeFixProvider)), Shared]
public class ResultCovarianceCodeFixProvider : CodeFixProvider
{
    private const string Title = "Convert the result union";

    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ["CS0029", "CS1503", "CS1662"];

    /// <inheritdoc/>
    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc/>
    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        if (await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false) is not { } root ||
            await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false) is not { } model)
        {
            return;
        }

        foreach (var diagnostic in context.Diagnostics)
        {
            if (root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not { } node ||
                (node as ExpressionSyntax ?? (node as ArgumentSyntax)?.Expression) is not { } expression ||
                Rewrite(expression, model, context.CancellationToken) is not { } rewritten)
            {
                continue;
            }

            context.RegisterCodeFix(
                CodeAction.Create(
                    Title,
                    _ => Task.FromResult(context.Document.WithSyntaxRoot(root.ReplaceNode(expression, rewritten))),
                    equivalenceKey: Title),
                diagnostic);
        }
    }

    // The expression as it must be written, or null when the fix does not take it.
    private static ExpressionSyntax? Rewrite(ExpressionSyntax expression, SemanticModel model, CancellationToken cancellationToken) =>
        Suffix(expression, model, cancellationToken) is { } suffix
            ? Converted(expression, suffix)
            : Typed(expression, model, cancellationToken);

    // A generic call whose one type argument was inferred from a union case, where the same generic type of the union is wanted: the type argument is
    // written. Null for anything else: an explicit type argument, more than one type parameter, a result that is not G<T> of that parameter, a wanted
    // type that is not G<union>, or a case that does not convert to that union.
    private static InvocationExpressionSyntax? Typed(ExpressionSyntax expression, SemanticModel model, CancellationToken cancellationToken)
    {
        if (expression is not InvocationExpressionSyntax invocation ||
            ((invocation.Expression as MemberAccessExpressionSyntax)?.Name ?? invocation.Expression as SimpleNameSyntax) is not IdentifierNameSyntax name ||
            model.GetSymbolInfo(invocation, cancellationToken).Symbol is not IMethodSymbol { TypeParameters.Length: 1 } method ||
            method.OriginalDefinition.ReturnType is not INamedTypeSymbol { TypeArguments.Length: 1 } declared ||
            !SymbolEqualityComparer.Default.Equals(declared.TypeArguments[0], method.OriginalDefinition.TypeParameters[0]) ||
            Wanted(expression, model.GetTypeInfo(expression, cancellationToken), model, cancellationToken) is not INamedTypeSymbol { TypeArguments.Length: 1 } wanted ||
            !SymbolEqualityComparer.Default.Equals(wanted.OriginalDefinition, declared.OriginalDefinition) ||
            !IsUnion(wanted.TypeArguments[0], model) ||
            model.Compilation.ClassifyCommonConversion(method.TypeArguments[0], wanted.TypeArguments[0]) is not { Exists: true, IsImplicit: true })
        {
            return null;
        }

        var typed = SyntaxFactory.GenericName(name.Identifier,
            SyntaxFactory.TypeArgumentList(SyntaxFactory.SingletonSeparatedList(
                SyntaxFactory.ParseTypeName(wanted.TypeArguments[0].ToMinimalDisplayString(model, expression.SpanStart)))));
        return invocation.ReplaceNode(name, typed.WithTriviaFrom(name));
    }

    private static bool IsUnion(ITypeSymbol type, SemanticModel model)
    {
        foreach (var union in new[] { "Fdw.Results.Result", "Fdw.Results.Result`1", "Fdw.Results.Unsuccessful" })
        {
            if (model.Compilation.GetTypeByMetadataName(union) is { } known && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, known))
                return true;
        }

        return false;
    }

    // What the expression needs: ".WithoutValue()" for a Result<D> where a Result is wanted, ".As<D, B>()" for a Result<D> where a Result<B> is wanted
    // and D converts to B by reference; null for anything else.
    private static string? Suffix(ExpressionSyntax expression, SemanticModel model, CancellationToken cancellationToken)
    {
        var info = model.GetTypeInfo(expression, cancellationToken);
        var valued = model.Compilation.GetTypeByMetadataName("Fdw.Results.Result`1");
        var plain = model.Compilation.GetTypeByMetadataName("Fdw.Results.Result");
        if (valued is null || plain is null ||
            info.Type is not INamedTypeSymbol { IsGenericType: true } from ||
            !SymbolEqualityComparer.Default.Equals(from.OriginalDefinition, valued) ||
            Wanted(expression, info, model, cancellationToken) is not INamedTypeSymbol to)
        {
            return null;
        }

        if (SymbolEqualityComparer.Default.Equals(to, plain))
            return ".WithoutValue()";

        if (!SymbolEqualityComparer.Default.Equals(to.OriginalDefinition, valued) ||
            model.Compilation.ClassifyCommonConversion(from.TypeArguments[0], to.TypeArguments[0]) is not { IsImplicit: true, IsReference: true })
        {
            return null;
        }

        var position = expression.SpanStart;
        return ".As<" + from.TypeArguments[0].ToMinimalDisplayString(model, position) + ", " +
               to.TypeArguments[0].ToMinimalDisplayString(model, position) + ">()";
    }

    // The type wanted where the expression stands. An argument the compiler could not convert (CS1503) records no converted type, so it is read from
    // the parameter of the one candidate the call was bound against, by the argument's name or by its place (r637). Elsewhere it is the converted type.
    private static ITypeSymbol? Wanted(ExpressionSyntax expression, TypeInfo info, SemanticModel model, CancellationToken cancellationToken)
    {
        if (expression.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Parent: { } call } list } argument)
            return info.ConvertedType;

        var symbol = model.GetSymbolInfo(call, cancellationToken);
        if ((symbol.Symbol ?? (symbol.CandidateSymbols.Length == 1 ? symbol.CandidateSymbols[0] : null)) is not IMethodSymbol method)
            return null;

        if (argument.NameColon is { } named)
        {
            foreach (var parameter in method.Parameters)
            {
                if (string.Equals(parameter.Name, named.Name.Identifier.ValueText, System.StringComparison.Ordinal))
                    return parameter.Type;
            }

            return null;
        }

        var index = list.Arguments.IndexOf(argument);
        return index >= 0 && index < method.Parameters.Length && !method.Parameters[index].IsParams ? method.Parameters[index].Type : null;
    }

    // Why the parentheses: a member access binds tighter than a cast, an await, a conditional or an operator, so those are wrapped first.
    private static ExpressionSyntax Converted(ExpressionSyntax expression, string suffix)
    {
        var text = expression.WithoutTrivia().ToFullString();
        var target = expression is IdentifierNameSyntax or MemberAccessExpressionSyntax or InvocationExpressionSyntax or ElementAccessExpressionSyntax
            or ParenthesizedExpressionSyntax or ThisExpressionSyntax
            ? text
            : "(" + text + ")";
        return SyntaxFactory.ParseExpression(target + suffix).WithTriviaFrom(expression);
    }
}

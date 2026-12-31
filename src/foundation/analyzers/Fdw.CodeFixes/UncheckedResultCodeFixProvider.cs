using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace Fdw.CodeFixes;

/// <summary>
/// Code fix for FDW012: a result nobody reads is checked, and its failure or its cancel is passed up (<see cref="ResultPassedUp"/>). A call whose
/// result is dropped, or kept in <c>_</c>, first gets a variable. It is offered only where the function around the call returns a result.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(UncheckedResultCodeFixProvider)), Shared]
public class UncheckedResultCodeFixProvider : CodeFixProvider
{
    private const string Title = "Check the result and pass its failure or cancel up";

    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create("FDW012");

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

        var diagnostic = context.Diagnostics.First();
        if (Rewrite(root, root.FindNode(diagnostic.Location.SourceSpan), model, context.CancellationToken) is { } rewritten)
        {
            context.RegisterCodeFix(
                CodeAction.Create(Title, cancellationToken => DocumentLineEnds.Format(context.Document, rewritten, cancellationToken), equivalenceKey: Title),
                diagnostic);
        }
    }

    private static SyntaxNode? Rewrite(SyntaxNode root, SyntaxNode node, SemanticModel model, CancellationToken cancellationToken)
    {
        var statement = node.AncestorsAndSelf().OfType<StatementSyntax>().FirstOrDefault();
        var call = statement switch
        {
            ExpressionStatementSyntax dropped => dropped.Expression,
            LocalDeclarationStatementSyntax { Declaration.Variables: [{ Initializer.Value: { } value }] } => value,
            _ => null,
        };

        if (statement is not { Parent: BlockSyntax } || call is null)
        {
            return null;
        }

        var kept = (statement as LocalDeclarationStatementSyntax)?.Declaration.Variables[0].Identifier.ValueText;
        var variable = kept is null or "_" ? VariableFor(call) : kept;
        if (ResultPassedUp.Statement(variable, model.GetTypeInfo(call, cancellationToken).Type, statement, model, cancellationToken) is not { } check ||
            (!string.Equals(variable, kept, System.StringComparison.Ordinal) && model.LookupSymbols(statement.SpanStart, name: variable).Any()))
        {
            return null;
        }

        var declaration = statement is LocalDeclarationStatementSyntax local
            ? local.ReplaceToken(local.Declaration.Variables[0].Identifier, SyntaxFactory.Identifier(variable).WithTriviaFrom(local.Declaration.Variables[0].Identifier))
            : SyntaxFactory.ParseStatement("var " + variable + " = " + call.WithoutTrivia().ToFullString() + ";").WithTriviaFrom(statement);
        return root.ReplaceNode(statement, new SyntaxNode[] { declaration.WithAdditionalAnnotations(Formatter.Annotation), check });
    }

    // The variable a dropped result is kept in: the called method's name in camel case with "Result" after it, `Save(...)` gives saveResult.
    private static string VariableFor(ExpressionSyntax call)
    {
        var inner = call is AwaitExpressionSyntax awaited ? awaited.Expression : call;
        if (inner is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" } configured })
        {
            inner = configured.Expression;
        }

        return (inner as InvocationExpressionSyntax)?.Expression switch
        {
            MemberAccessExpressionSyntax member => CamelCase(member.Name.Identifier.ValueText),
            SimpleNameSyntax simple => CamelCase(simple.Identifier.ValueText),
            _ => "result",
        };
    }

    private static string CamelCase(string method) => char.ToLowerInvariant(method[0]) + method.Substring(1) + "Result";
}

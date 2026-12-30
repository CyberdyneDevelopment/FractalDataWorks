using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.LogOwners;

/// <summary>Writes <c>logger.ForOwner&lt;TheClass&gt;()</c> where a class logs with a logger that is not its own.</summary>
internal static class Handover
{
    private const string Namespace = "Fdw.MessageLogging";

    /// <summary>Writes it.</summary>
    /// <param name="edits">The changes.</param>
    /// <param name="document">The document.</param>
    /// <param name="logger">The expression that gives the logger.</param>
    /// <param name="owner">The class that logs, as text.</param>
    /// <param name="mayBeNull">Whether the logger may be absent, so its absence is passed on.</param>
    public static void Write(DocumentEdits edits, DocumentId document, ExpressionSyntax logger, string owner, bool mayBeNull)
    {
        // Moq reads the argument matcher itself, so the owner is written in it.
        if (Matched(logger) is { } matched)
        {
            edits.Insert(document, matched.Span.End, "<" + owner + ">");
            return;
        }

        var call = (mayBeNull && logger is not ConditionalAccessExpressionSyntax ? "?" : string.Empty) + ".ForOwner<" + owner + ">()";
        if (IsPrimary(logger))
        {
            edits.Insert(document, logger.Span.End, call);
        }
        else
        {
            edits.Insert(document, logger.SpanStart, "(");
            edits.Insert(document, logger.Span.End, ")" + call);
        }

        AddUsing(edits, document, logger.SyntaxTree.GetCompilationUnitRoot());
    }

    // The word ILogger of It.IsAny<ILogger>() or It.Is<ILogger>(...).
    private static IdentifierNameSyntax? Matched(ExpressionSyntax logger) =>
        logger is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "It" }, Name: GenericNameSyntax { TypeArgumentList.Arguments: [var type] } } }
            ? type.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().LastOrDefault(word => string.Equals(word.Identifier.ValueText, "ILogger", StringComparison.Ordinal))
            : null;

    private static bool IsPrimary(ExpressionSyntax expression) => expression is SimpleNameSyntax or MemberAccessExpressionSyntax or InvocationExpressionSyntax or
        ElementAccessExpressionSyntax or BaseObjectCreationExpressionSyntax or ParenthesizedExpressionSyntax or ConditionalAccessExpressionSyntax or
        PostfixUnaryExpressionSyntax or InstanceExpressionSyntax;

    // In the order of the usings that are there: System first, then by the alphabet.
    private static void AddUsing(DocumentEdits edits, DocumentId document, CompilationUnitSyntax root)
    {
        if (root.Usings.Any(directive => string.Equals(directive.Name?.ToString(), Namespace, StringComparison.Ordinal)))
        {
            return;
        }

        var end = root.SyntaxTree.GetText().ToString().Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var line = "using " + Namespace + ";";
        if (root.Usings.FirstOrDefault(IsAfter) is { } next)
        {
            edits.Insert(document, next.SpanStart, line + end);
        }
        else if (root.Usings.LastOrDefault() is { } last)
        {
            edits.Insert(document, last.Span.End, end + line);
        }
        else if (root.Members.FirstOrDefault() is { } member)
        {
            edits.Insert(document, member.SpanStart, line + end + end);
        }
    }

    private static bool IsAfter(UsingDirectiveSyntax directive) =>
        directive is { Alias: null, Name: { } name } && !directive.StaticKeyword.IsKind(SyntaxKind.StaticKeyword) &&
        !name.ToString().StartsWith("System", StringComparison.Ordinal) && string.CompareOrdinal(name.ToString(), Namespace) > 0;
}

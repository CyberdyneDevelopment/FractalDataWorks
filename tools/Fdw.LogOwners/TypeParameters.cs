using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.LogOwners;

/// <summary>Gives a class or a method one more type parameter, with its line in the documentation.</summary>
internal static class TypeParameters
{
    /// <summary>Adds the type parameter after those that are there.</summary>
    /// <param name="edits">The changes.</param>
    /// <param name="document">The document.</param>
    /// <param name="declaration">The class or method.</param>
    /// <param name="identifier">Its identifier.</param>
    /// <param name="parameters">Its type parameters; <see langword="null"/> when it has none.</param>
    /// <param name="name">The name of the new one.</param>
    /// <param name="meaning">What it is, for the documentation.</param>
    public static void Add(DocumentEdits edits, DocumentId document, SyntaxNode declaration, SyntaxToken identifier, TypeParameterListSyntax? parameters, string name, string meaning)
    {
        if (parameters is null)
        {
            edits.Insert(document, identifier.Span.End, "<" + name + ">");
        }
        else
        {
            edits.Insert(document, parameters.GreaterThanToken.SpanStart, ", " + name);
        }

        if (declaration.GetLeadingTrivia().Select(trivia => trivia.GetStructure()).OfType<DocumentationCommentTriviaSyntax>().LastOrDefault() is not { } comment ||
            comment.Content.Any(part => part is XmlEmptyElementSyntax { Name.LocalName.ValueText: "inheritdoc" }))
        {
            return;
        }

        // Before the parameters, or at the end where there are none, on a line of its own with the indent of the declaration.
        var line = "/// <typeparam name=\"" + name + "\">" + meaning + "</typeparam>";
        var end = declaration.SyntaxTree.GetText().ToString().Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var indent = new string(' ', declaration.GetLocation().GetLineSpan().StartLinePosition.Character);
        if (comment.Content.OfType<XmlElementSyntax>().FirstOrDefault(part => part.StartTag.Name.LocalName.ValueText is "param" or "returns") is { } next)
        {
            edits.Insert(document, next.SpanStart, line["/// ".Length..] + end + indent + "/// ");
        }
        else
        {
            edits.Insert(document, comment.FullSpan.End, indent + line + end);
        }
    }
}

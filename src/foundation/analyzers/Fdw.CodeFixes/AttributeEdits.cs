using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.CodeFixes;

/// <summary>
/// Writes result codes into the declared list of a method: the codes that stand alone into <c>[ReturnsResultCodes]</c>, each range into
/// its own <c>[ReturnsResultCodeRange]</c> (FDW-5478).
/// </summary>
/// <remarks>
/// <para>
/// The attributes are found by their simple names, because the analyzers have already resolved the real symbols to decide there is a
/// list to edit; the fix only decides where in the syntax the codes go. A new attribute goes on its own line after the method's last
/// attribute, or first when it has none, with the method's indentation and the document's line ending; the doc comment stays above
/// everything.
/// </para>
/// </remarks>
internal static class AttributeEdits
{
    private const string CodesName = "ReturnsResultCodes";
    private const string RangeName = "ReturnsResultCodeRange";
    private const string ArgumentName = "ReturnsCodesOfArgument";

    /// <summary>
    /// Writes <paramref name="codes"/> into the declared list of <paramref name="method"/>.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="codes">The codes to write.</param>
    /// <param name="creates">Whether the method has no list yet, so one is written even when there are no codes.</param>
    /// <param name="eol">The line ending of the document.</param>
    /// <returns>The method with the codes in its list.</returns>
    public static MethodDeclarationSyntax Apply(MethodDeclarationSyntax method, ResultCodeRanges codes, bool creates, string eol)
    {
        var singles = codes.Singles;
        var spans = codes.Spans;
        var added = new List<AttributeListSyntax>();
        var lists = method.AttributeLists;

        if (singles.Count > 0 && Find(lists, CodesName) is { } found)
        {
            lists = lists.Replace(found.List, found.List.ReplaceNode(found.Attribute, Extend(found.Attribute, singles)));
        }
        else if (singles.Count > 0 || (creates && spans.Count == 0))
        {
            added.Add(NewList(CodesName, singles));
        }

        foreach (var span in spans)
        {
            added.Add(NewList(RangeName, [span.First, span.Last]));
        }

        method = method.WithAttributeLists(lists);
        return added.Count == 0 ? method : Place(method, added, eol);
    }

    /// <summary>
    /// Writes <c>[ReturnsCodesOfArgument(nameof(a), nameof(b))]</c> on <paramref name="method"/>, naming the parameters whose arguments it returns the
    /// codes of, on its own line after the method's last attribute (FDW-5881). A string parameter, given as <c>name=Collection</c>, is written in an
    /// attribute of its own per collection, <c>[ReturnsCodesOfArgument(nameof(code), Collection = typeof(Collection))]</c> (FDW-6170).
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="names">The parameter names, in the order to write them; a string parameter as <c>name=Collection</c>.</param>
    /// <param name="eol">The line ending of the document.</param>
    /// <returns>The method with the declaration written.</returns>
    public static MethodDeclarationSyntax ApplyNames(MethodDeclarationSyntax method, IReadOnlyList<string> names, string eol)
    {
        var lists = new List<AttributeListSyntax>();
        var plain = names.Where(name => name.IndexOf('=') < 0).ToList();
        if (plain.Count > 0)
        {
            lists.Add(NamesList(plain, null));
        }

        foreach (var group in names.Where(name => name.IndexOf('=') >= 0).GroupBy(name => name.Substring(name.IndexOf('=') + 1), StringComparer.Ordinal))
        {
            lists.Add(NamesList([.. group.Select(name => name.Substring(0, name.IndexOf('=')))], group.Key));
        }

        return Place(method, lists, eol);
    }

    private static AttributeListSyntax NamesList(List<string> names, string? collection)
    {
        var items = new List<SyntaxNodeOrToken>();
        foreach (var name in names)
        {
            if (items.Count > 0)
            {
                items.Add(SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(SyntaxFactory.Space));
            }

            items.Add(SyntaxFactory.AttributeArgument(SyntaxFactory.ParseExpression("nameof(" + name + ")")));
        }

        if (collection is not null)
        {
            items.Add(SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(SyntaxFactory.Space));
            items.Add(SyntaxFactory.AttributeArgument(
                SyntaxFactory.NameEquals(
                    SyntaxFactory.IdentifierName("Collection"),
                    SyntaxFactory.Token(SyntaxKind.EqualsToken).WithLeadingTrivia(SyntaxFactory.Space).WithTrailingTrivia(SyntaxFactory.Space)),
                null,
                SyntaxFactory.ParseExpression("typeof(" + collection + ")")));
        }

        var attribute = SyntaxFactory.Attribute(
            SyntaxFactory.IdentifierName(ArgumentName),
            SyntaxFactory.AttributeArgumentList(SyntaxFactory.SeparatedList<AttributeArgumentSyntax>(items)));
        return SyntaxFactory.AttributeList(SyntaxFactory.SingletonSeparatedList(attribute));
    }

    /// <summary>
    /// Writes <paramref name="codes"/> as the declared list of <paramref name="type"/>, the default of the members that declare none
    /// (FDW-5806): the codes that stand alone into <c>[ReturnsResultCodes]</c>, each range into its own <c>[ReturnsResultCodeRange]</c>, on
    /// their own lines above the type with its indentation and the document's line ending, the doc comment staying above everything.
    /// </summary>
    /// <param name="type">The type, which declares no list yet.</param>
    /// <param name="codes">The codes to write.</param>
    /// <param name="eol">The line ending of the document.</param>
    /// <returns>The type with the list written.</returns>
    public static BaseTypeDeclarationSyntax ApplyToType(BaseTypeDeclarationSyntax type, ResultCodeRanges codes, string eol)
    {
        var added = new List<AttributeListSyntax>();
        if (codes.Singles.Count > 0)
        {
            added.Add(NewList(CodesName, codes.Singles));
        }

        foreach (var span in codes.Spans)
        {
            added.Add(NewList(RangeName, [span.First, span.Last]));
        }

        return added.Count == 0 ? type : Place(type, added, eol);
    }

    private static T Place<T>(T declaration, List<AttributeListSyntax> added, string eol)
        where T : MemberDeclarationSyntax
    {
        var end = SyntaxFactory.EndOfLine(eol);
        var lists = declaration.AttributeLists;
        if (lists.Count > 0)
        {
            var indent = Indent(lists[lists.Count - 1].GetLeadingTrivia());
            foreach (var list in added)
            {
                lists = lists.Add(list.WithLeadingTrivia(indent).WithTrailingTrivia(end));
            }

            return (T)declaration.WithAttributeLists(lists);
        }

        var first = declaration.GetFirstToken();
        var leading = first.LeadingTrivia;
        var indentOnly = Indent(leading);
        declaration = declaration.ReplaceToken(first, first.WithLeadingTrivia(indentOnly));

        var placed = new List<AttributeListSyntax>();
        for (var index = 0; index < added.Count; index++)
        {
            placed.Add(added[index].WithLeadingTrivia(index == 0 ? leading : indentOnly).WithTrailingTrivia(end));
        }

        return (T)declaration.WithAttributeLists(SyntaxFactory.List(placed));
    }

    private static SyntaxTriviaList Indent(SyntaxTriviaList trivia)
    {
        var whitespace = trivia.Where(item => item.IsKind(SyntaxKind.WhitespaceTrivia)).ToList();
        return whitespace.Count == 0 ? SyntaxFactory.TriviaList() : SyntaxFactory.TriviaList(whitespace[whitespace.Count - 1]);
    }

    private static AttributeListSyntax NewList(string name, List<int> codes)
    {
        var attribute = SyntaxFactory.Attribute(SyntaxFactory.IdentifierName(name));
        if (codes.Count > 0)
        {
            attribute = attribute.WithArgumentList(SyntaxFactory.AttributeArgumentList(SyntaxFactory.SeparatedList<AttributeArgumentSyntax>(Arguments(new List<SyntaxNodeOrToken>(), codes))));
        }

        return SyntaxFactory.AttributeList(SyntaxFactory.SingletonSeparatedList(attribute));
    }

    private static AttributeSyntax Extend(AttributeSyntax attribute, List<int> codes)
    {
        var items = new List<SyntaxNodeOrToken>();
        if (attribute.ArgumentList is { } existing)
        {
            items.AddRange(existing.Arguments.GetWithSeparators());
        }

        var arguments = SyntaxFactory.SeparatedList<AttributeArgumentSyntax>(Arguments(items, codes));
        return attribute.WithArgumentList(attribute.ArgumentList is null
            ? SyntaxFactory.AttributeArgumentList(arguments)
            : attribute.ArgumentList.WithArguments(arguments));
    }

    internal static List<SyntaxNodeOrToken> Arguments(List<SyntaxNodeOrToken> items, List<int> codes)
    {
        foreach (var code in codes)
        {
            if (items.Count > 0)
            {
                items.Add(SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(SyntaxFactory.Space));
            }

            items.Add(SyntaxFactory.AttributeArgument(SyntaxFactory.LiteralExpression(SyntaxKind.NumericLiteralExpression, SyntaxFactory.Literal(code))));
        }

        return items;
    }

    private static (AttributeListSyntax List, AttributeSyntax Attribute)? Find(SyntaxList<AttributeListSyntax> lists, string name)
    {
        foreach (var list in lists)
        {
            foreach (var attribute in list.Attributes)
            {
                var simple = attribute.Name switch
                {
                    QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
                    SimpleNameSyntax plain => plain.Identifier.ValueText,
                    AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
                    _ => string.Empty,
                };

                if (string.Equals(simple, name, StringComparison.Ordinal) || string.Equals(simple, name + "Attribute", StringComparison.Ordinal))
                {
                    return (list, attribute);
                }
            }
        }

        return null;
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.CodeFixes;

/// <summary>
/// Finds the members whose own exact list, <c>[ReturnsResultCodes(...)]</c>, names an old number of a move (FDW-6097).
/// </summary>
/// <remarks>
/// <para>
/// By syntax: a list is a line of number literals, and a file with no such line costs no semantic model. A <c>[ReturnsResultCodeRange]</c> is never
/// looked at, so a moved number inside a band range is not a finding. A list on a type is the default of its members, which the fix writes only as
/// bands, so one that names a moved number is by hand and is listed for a person, not rewritten.
/// </para>
/// </remarks>
internal static class ResultCodeRefreshDiscovery
{
    private const string CodesName = "ReturnsResultCodes";

    private const string TypeReason = "its list is on its type, the default of the members that declare none; the refresh rewrites the lines of members only";

    /// <summary>Finds the members to look at in the documents <paramref name="isIncluded"/> accepts.</summary>
    /// <param name="solution">The solution.</param>
    /// <param name="moves">The moves.</param>
    /// <param name="isIncluded">Whether a file path is one the refresh may look at and change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The methods and the types.</returns>
    public static async Task<RefreshFound> FindAsync(Solution solution, ResultCodeMoves moves, Func<string?, bool> isIncluded, CancellationToken cancellationToken)
    {
        var found = new RefreshFound([], []);
        foreach (var document in solution.Projects.SelectMany(project => project.Documents).Where(document => isIncluded(document.FilePath)))
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root)
            {
                await CollectAsync(document, root, moves, found, cancellationToken).ConfigureAwait(false);
            }
        }

        return found;
    }

    private static async Task CollectAsync(Document document, SyntaxNode root, ResultCodeMoves moves, RefreshFound found, CancellationToken cancellationToken)
    {
        // Why the bodies are not entered: an attribute of a member or a type is never inside one, and most of a file is bodies.
        var owners = root.DescendantNodes(node => node is not (BlockSyntax or ArrowExpressionClauseSyntax or EqualsValueClauseSyntax))
            .OfType<MemberDeclarationSyntax>()
            .Where(owner => owner is MethodDeclarationSyntax or BaseTypeDeclarationSyntax);
        foreach (var owner in owners)
        {
            var lines = LinesOf(owner);
            if (!lines.Any(line => line.Numbers.Any(moves.IsMoved)))
            {
                continue;
            }

            if (owner is MethodDeclarationSyntax method)
            {
                found.Methods.Add(new RefreshCandidate(document.Id, method, Reported(method), lines));
            }
            else if (await TypeListAsync(document, (BaseTypeDeclarationSyntax)owner, lines, moves, cancellationToken).ConfigureAwait(false) is { } listed)
            {
                found.Types.Add(listed);
            }
        }
    }

    // Why made here and not held in a field: the diagnostic is only what the solver is handed to load a method by its location, the shape FDW066 reports,
    // and a descriptor held in a field of this assembly asks for release tracking (RS2008). The solver makes its own solved diagnostic the same way.
    private static Diagnostic Reported(MethodDeclarationSyntax method) =>
        Diagnostic.Create(new DiagnosticDescriptor("FDW066", "refresh", "refresh", "Usage", DiagnosticSeverity.Info, isEnabledByDefault: true), method.Identifier.GetLocation());

    private static List<RefreshAttributeLine> LinesOf(MemberDeclarationSyntax owner)
    {
        var lines = new List<RefreshAttributeLine>();
        foreach (var attribute in owner.AttributeLists.SelectMany(list => list.Attributes).Where(IsCodes))
        {
            var numbers = new List<int>();
            var allNumbers = true;
            if (attribute.ArgumentList is { } arguments)
            {
                foreach (var argument in arguments.Arguments)
                {
                    if (argument is { NameColon: null, NameEquals: null, Expression: LiteralExpressionSyntax { Token.Value: int number } })
                    {
                        numbers.Add(number);
                    }
                    else
                    {
                        allNumbers = false;
                    }
                }
            }

            lines.Add(new RefreshAttributeLine(attribute, numbers, allNumbers));
        }

        return lines;
    }

    // Why the simple name: the analyzers have resolved the real symbol to decide there is a list; the edit only finds the line in the syntax.
    private static bool IsCodes(AttributeSyntax attribute)
    {
        var simple = attribute.Name switch
        {
            QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
            SimpleNameSyntax plain => plain.Identifier.ValueText,
            AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
            _ => string.Empty,
        };
        return string.Equals(simple, CodesName, StringComparison.Ordinal) || string.Equals(simple, CodesName + "Attribute", StringComparison.Ordinal);
    }

    private static async Task<ResultCodeRefreshMember?> TypeListAsync(
        Document document,
        BaseTypeDeclarationSyntax type,
        List<RefreshAttributeLine> lines,
        ResultCodeMoves moves,
        CancellationToken cancellationToken)
    {
        if (await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model ||
            model.GetDeclaredSymbol(type, cancellationToken) is not { } symbol)
        {
            return null;
        }

        var written = ResultCodeSet.Of(lines.SelectMany(line => line.Numbers).Select(number => (number, number))).ToText();
        var named = lines.SelectMany(line => line.Numbers).Where(moves.IsMoved).Distinct().OrderBy(number => number).ToList();
        return new ResultCodeRefreshMember(
            symbol.ToDisplayString(),
            document.Project.AssemblyName,
            type.SyntaxTree.FilePath,
            type.Identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
            written,
            null,
            ResultCodeRefreshOutcome.LeftForAPerson,
            TypeReason + " (names " + string.Join(", ", named.Select(number => number.ToString(CultureInfo.InvariantCulture))) + ")",
            null,
            named);
    }
}

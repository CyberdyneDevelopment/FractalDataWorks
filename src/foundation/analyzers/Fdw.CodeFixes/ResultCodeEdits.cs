using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.CodeFixes;

/// <summary>
/// The edits of the result-code fix, for one document and all the diagnostics of it that the fix handles at once (FDW-5478).
/// </summary>
/// <remarks>
/// <para>
/// One entry point serves the code action (one diagnostic) and Fix All (every diagnostic of a document): the edits are collected per
/// method first and written once, so many sites in one method edit its declared list once and not once each.
/// </para>
/// <para>
/// Handled: FDW064 on a failure branch (the branch's return is replaced by the dispatch, and the codes a dispatch carries that the
/// method's list lacks are added to the list), FDW065 on a return (the codes it can carry are added to the method's list), and FDW066
/// on a method with no list (the list is written). What each needs the analyzers state as diagnostic properties; a diagnostic without
/// them is not handled, and nothing is made up for it.
/// </para>
/// </remarks>
internal static class ResultCodeEdits
{
    private const string NamespaceName = "Fdw.Results";

    /// <summary>Whether the diagnostic carries what the fix needs.</summary>
    /// <param name="diagnostic">The diagnostic.</param>
    /// <returns><see langword="true"/> when the fix can write an edit for it.</returns>
    public static bool CanFix(Diagnostic diagnostic)
    {
        var properties = diagnostic.Properties;
        switch (diagnostic.Id)
        {
            case "FDW064":
                return properties.ContainsKey(ResultCodeFixProperties.Region) &&
                       properties.ContainsKey(ResultCodeFixProperties.Received) &&
                       properties.ContainsKey(ResultCodeFixProperties.ResultArgument) &&
                       diagnostic.AdditionalLocations.Count == 1;
            case "FDW065":
                return properties.TryGetValue(ResultCodeFixProperties.Missing, out var missing) &&
                       ResultCodeRanges.Parse(missing) is { IsEmpty: false };
            case "FDW066":
                return properties.TryGetValue(ResultCodeFixProperties.Carried, out var carried) &&
                       ResultCodeRanges.Parse(carried) is not null;
            default:
                return false;
        }
    }

    /// <summary>Applies the edits of <paramref name="diagnostics"/> to <paramref name="document"/>.</summary>
    /// <param name="document">The document the diagnostics are in.</param>
    /// <param name="diagnostics">The diagnostics to handle.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document with the edits made; the document itself when none applies.</returns>
    public static async Task<Document> ApplyAsync(Document document, List<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var eol = text.ToString().IndexOf("\r\n", StringComparison.Ordinal) >= 0 ? "\r\n" : "\n";

        var dispatches = new Dictionary<ExpressionSyntax, DispatchEdit>();
        var methods = new Dictionary<MethodDeclarationSyntax, MethodEdit>();
        var types = new Dictionary<BaseTypeDeclarationSyntax, ResultCodeRanges>();
        foreach (var diagnostic in diagnostics)
        {
            Collect(root, diagnostic, dispatches, methods, types);
        }

        return dispatches.Count == 0 && types.Count == 0 && methods.Values.All(edit => edit.Codes is null)
            ? document
            : document.WithSyntaxRoot(Rewrite(root, dispatches, methods, types, eol));
    }

    private static void Collect(
        SyntaxNode root,
        Diagnostic diagnostic,
        Dictionary<ExpressionSyntax, DispatchEdit> dispatches,
        Dictionary<MethodDeclarationSyntax, MethodEdit> methods,
        Dictionary<BaseTypeDeclarationSyntax, ResultCodeRanges> types)
    {
        if (!CanFix(diagnostic))
        {
            return;
        }

        var properties = diagnostic.Properties;
        switch (diagnostic.Id)
        {
            case "FDW064":
                if (FindExpression(root, diagnostic.AdditionalLocations[0]) is not { } target ||
                    !properties.TryGetValue(ResultCodeFixProperties.Received, out var received) ||
                    !properties.TryGetValue(ResultCodeFixProperties.ResultArgument, out var argument) ||
                    received is null ||
                    argument is null)
                {
                    return;
                }

                dispatches[target] = new DispatchEdit(
                    received,
                    argument,
                    properties.TryGetValue(ResultCodeFixProperties.ContextMessage, out var kept) && string.Equals(kept, "true", StringComparison.Ordinal),
                    properties.TryGetValue(ResultCodeFixProperties.ReceivedHasValue, out var valued) && string.Equals(valued, "true", StringComparison.Ordinal));

                if (EnclosingMethod(target) is { } enclosing &&
                    properties.TryGetValue(ResultCodeFixProperties.Missing, out var absent) &&
                    ResultCodeRanges.Parse(absent) is { } toAdd)
                {
                    Edit(methods, enclosing).AddMissing(toAdd);
                }

                break;
            case "FDW065":
                if (EnclosingMethod(root.FindNode(diagnostic.Location.SourceSpan)) is { } returning &&
                    ResultCodeRanges.Parse(properties[ResultCodeFixProperties.Missing]) is { } outside)
                {
                    Edit(methods, returning).AddMissing(outside);
                }

                break;
            case "FDW066":
                if (EnclosingMethod(root.FindNode(diagnostic.Location.SourceSpan)) is { } undeclared &&
                    ResultCodeRanges.Parse(properties[ResultCodeFixProperties.Carried]) is { } carried)
                {
                    // Why the type: the solver says the members of it share one list, so it is written once, on the type (FDW-5806).
                    if (properties.ContainsKey(ResultCodeFixProperties.TypeLevel) && undeclared.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault() is { } owner)
                    {
                        types[owner] = carried;
                    }
                    else
                    {
                        var edit = Edit(methods, undeclared);
                        edit.AddCreate(carried);
                        if (properties.TryGetValue(ResultCodeFixProperties.Arguments, out var arguments) && arguments is not null)
                        {
                            edit.AddNames(arguments.Split(';'));
                        }
                    }
                }

                break;
        }
    }

    private static SyntaxNode Rewrite(
        SyntaxNode root,
        Dictionary<ExpressionSyntax, DispatchEdit> dispatches,
        Dictionary<MethodDeclarationSyntax, MethodEdit> methods,
        Dictionary<BaseTypeDeclarationSyntax, ResultCodeRanges> types,
        string eol)
    {
        var tracked = root.TrackNodes(dispatches.Keys.Cast<SyntaxNode>().Concat(methods.Keys).Concat(types.Keys));

        var current = new Dictionary<SyntaxNode, DispatchEdit>();
        foreach (var pair in dispatches)
        {
            if (tracked.GetCurrentNode(pair.Key) is { } now)
            {
                current[now] = pair.Value;
            }
        }

        var rewritten = tracked.ReplaceNodes(current.Keys, (original, _) => BuildDispatch(original, current[original]));

        foreach (var pair in methods)
        {
            if (pair.Value.Codes is { } codes && rewritten.GetCurrentNode(pair.Key) is { } method)
            {
                var edited = AttributeEdits.Apply(method, codes, pair.Value.Create is not null, eol);
                rewritten = rewritten.ReplaceNode(method, pair.Value.Names.Count > 0 ? AttributeEdits.ApplyNames(edited, pair.Value.Names, eol) : edited);
            }
        }

        foreach (var pair in types)
        {
            if (rewritten.GetCurrentNode(pair.Key) is { } type)
            {
                rewritten = rewritten.ReplaceNode(type, AttributeEdits.ApplyToType(type, pair.Value, eol));
            }
        }

        return dispatches.Keys.Cast<SyntaxNode>().Concat(methods.Keys).Concat(types.Keys).All(SeesTheResults)
            ? rewritten
            : EnsureUsing(rewritten, eol);
    }

    // Why ResultCode() and not FailureResultCode(): it is the key Fdw.Results documents for a dispatch (FDW-6063), the failure code for a failure
    // and the cancelled code for a cancel, so a cancel that reaches the dispatch finds CancelledResultType and stays a cancel (FDW-6663).
    // Why parsed text: the dispatch is written as one expression whose spacing is the text's, so the result is the same wherever it is
    // run, and the replaced expression's own trivia carries over.
    private static ExpressionSyntax BuildDispatch(SyntaxNode original, DispatchEdit edit)
    {
        // A 2.0 failure handed to its union's case constructor (new Result<T>(Failure.From(message))) keeps the message the same way (FDW-8212);
        // the analyzer has already checked that the constructor is a union's and the call makes a failure.
        var failure = original is BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: { Count: 1 } created } ? created[0].Expression : original;
        var message = edit.KeepsMessage && failure is InvocationExpressionSyntax { ArgumentList.Arguments: { Count: 1 } arguments }
            ? arguments[0].Expression.WithoutTrivia().ToFullString()
            : string.Empty;

        // ResultCode() and Process take a Result; a received Result<T> is read and handed over as WithoutValue(), which keeps its failure or
        // cancel (FDW-8863).
        var handed = edit.Received + (edit.ReceivedHasValue ? ".WithoutValue()" : string.Empty);
        var text = "ResultTypes.ByCode(" + handed + ".ResultCode()).Process<" + edit.ResultArgument + ">(" +
                   handed + ", new ResultContext(" + message + "))";
        return SyntaxFactory.ParseExpression(text).WithTriviaFrom(original);
    }

    // Code in the namespace Fdw.Results, or in one below it, sees the attributes and the dispatch with no directive (FDW-10160).
    private static bool SeesTheResults(SyntaxNode node)
    {
        var enclosing = string.Join(".", node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(declared => declared.Name.ToString()));
        return string.Equals(enclosing, NamespaceName, StringComparison.Ordinal) || enclosing.StartsWith(NamespaceName + ".", StringComparison.Ordinal);
    }

    // Why the space is written here: an editor formats what a fix adds, and the runner of a whole solution writes the text as it stands (FDW-10160).
    private static SyntaxNode EnsureUsing(SyntaxNode root, string eol)
    {
        if (root is not CompilationUnitSyntax unit ||
            unit.DescendantNodes().OfType<UsingDirectiveSyntax>().Any(directive => string.Equals(directive.Name?.ToString(), NamespaceName, StringComparison.Ordinal)))
        {
            return root;
        }

        var end = SyntaxFactory.EndOfLine(eol);
        var added = SyntaxFactory.UsingDirective(SyntaxFactory.ParseName(NamespaceName))
            .WithUsingKeyword(SyntaxFactory.Token(SyntaxFactory.TriviaList(), SyntaxKind.UsingKeyword, SyntaxFactory.TriviaList(SyntaxFactory.Space)));
        return unit.Usings.Count > 0
            ? unit.AddUsings(added.WithTrailingTrivia(end))
            : unit.WithUsings(SyntaxFactory.SingletonList(added.WithTrailingTrivia(end, end)));
    }

    private static MethodEdit Edit(Dictionary<MethodDeclarationSyntax, MethodEdit> methods, MethodDeclarationSyntax method)
    {
        if (!methods.TryGetValue(method, out var edit))
        {
            edit = new MethodEdit();
            methods[method] = edit;
        }

        return edit;
    }

    private static MethodDeclarationSyntax? EnclosingMethod(SyntaxNode node) =>
        node.AncestorsAndSelf().OfType<MethodDeclarationSyntax>().FirstOrDefault();

    // Why the exact span: the diagnostic names the expression to replace by its location, and the smallest node of that span is it.
    private static ExpressionSyntax? FindExpression(SyntaxNode root, Location location)
    {
        var node = root.FindNode(location.SourceSpan, getInnermostNodeForTie: true);
        return node is ExpressionSyntax expression && expression.Span == location.SourceSpan ? expression : null;
    }
}

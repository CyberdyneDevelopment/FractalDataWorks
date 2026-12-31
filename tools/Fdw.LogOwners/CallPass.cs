using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.LogOwners;

/// <summary>The second pass: each use of a Log class writes its owner, which is the <c>T</c> of the logger the call passes.</summary>
internal sealed class CallPass(Solution solution, IReadOnlySet<string> logClasses, CancellationToken cancellationToken)
{
    /// <summary>Gets the changes.</summary>
    public DocumentEdits Edits { get; } = new();

    /// <summary>Gets what the pass could not write, one line each.</summary>
    public List<string> Left { get; } = [];

    /// <summary>Makes the changes.</summary>
    public async Task Run(CancellationToken cancellationToken)
    {
        foreach (var document in solution.Projects.SelectMany(project => project.Documents))
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
            {
                continue;
            }

            var names = root.DescendantNodes(descendIntoTrivia: true).OfType<IdentifierNameSyntax>().Where(name => logClasses.Contains(name.Identifier.ValueText)).ToList();
            if (names.Count == 0)
            {
                continue;
            }

            var model = (await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))!;
            foreach (var name in names.Where(name => IsLogClass(model, name)))
            {
                Write(document.Id, model, name);
            }
        }
    }

    // The class is generic now, so a use without its owner has the wrong number of type arguments.
    private bool IsLogClass(SemanticModel model, IdentifierNameSyntax name) => LogClasses(model, name).Any();

    private IEnumerable<INamedTypeSymbol> LogClasses(SemanticModel model, IdentifierNameSyntax name)
    {
        var found = model.GetSymbolInfo(name, cancellationToken);
        return found.CandidateSymbols.Append(found.Symbol).OfType<INamedTypeSymbol>().Where(type => type.Arity > 0 && LoggerTypes.IsLogClass(type.OriginalDefinition));
    }

    // The member that is read of the Log class, looked up in the class: the use does not bind until it writes the owner.
    private bool IsMethod(SemanticModel model, IdentifierNameSyntax name) =>
        name.Ancestors().OfType<MemberAccessExpressionSyntax>().FirstOrDefault(access => !access.Name.Span.Contains(name.Span)) is { } read &&
        LogClasses(model, name).Any(type => type.OriginalDefinition.GetMembers(read.Name.Identifier.ValueText).OfType<IMethodSymbol>().Any());

    private void Write(DocumentId document, SemanticModel model, IdentifierNameSyntax name)
    {
        if (name.FirstAncestorOrSelf<CrefSyntax>() is not null)
        {
            Edits.Insert(document, name.Span.End, "{T}");
            return;
        }

        if (name.Ancestors().Any(above => above is TypeOfExpressionSyntax or InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } }))
        {
            Edits.Insert(document, name.Span.End, "<>");
            return;
        }

        if (OwnerOf(document, model, name) is { } owner)
        {
            Edits.Insert(document, name.Span.End, "<" + DeclarationPass.TextOf(owner, model, name.SpanStart, cancellationToken) + ">");
            return;
        }

        Left.Add(SlotCollector.Place(name) + " " + name.Identifier.ValueText + ": its logger has no owner");
    }

    private ITypeSymbol? OwnerOf(DocumentId document, SemanticModel model, IdentifierNameSyntax name)
    {
        SyntaxNode whole = name;
        while (whole.Parent is MemberAccessExpressionSyntax or QualifiedNameSyntax or AliasQualifiedNameSyntax)
        {
            whole = whole.Parent;
        }

        var enclosing = DeclarationPass.Enclosing(model, name.SpanStart, cancellationToken);
        if (whole.Parent is not InvocationExpressionSyntax call || call.Expression != whole)
        {
            // A log method passed as a delegate has the owner of the loggers the delegate is called with; a constant is read by the class it is in.
            return IsMethod(model, name) ? OwnerOfDelegate(model, whole) : enclosing;
        }

        var loggers = call.ArgumentList.Arguments.Select(argument => argument.Expression).ToList();
        if (loggers.Select(logger => OwnerOf(document, model, logger)).FirstOrDefault(owner => owner is not null) is { } found)
        {
            return found;
        }

        // A logger that stays plain, such as one an interface has: the class that logs with it is its owner here, or the class whose own it is in a static one.
        if (loggers.Find(logger => LoggerTypes.HasNoOwner(model.GetTypeInfo(logger, cancellationToken).Type)) is not { } plain)
        {
            return enclosing;
        }

        var owner = enclosing is null ? DeclarationPass.Holder(model, plain, cancellationToken) : enclosing;
        if (owner is not null)
        {
            Handover.Write(Edits, document, plain, DeclarationPass.TextOf(owner, model, plain.SpanStart, cancellationToken), mayBeNull: false);
        }

        return owner;
    }

    // The type parameter of the loggers that the method a place is in is given; null when it is given none.
    private ITypeSymbol? Given(SemanticModel model, int position)
    {
        for (var above = model.GetEnclosingSymbol(position, cancellationToken); above is not null and not INamedTypeSymbol; above = above.ContainingSymbol)
        {
            if (above is IMethodSymbol method &&
                method.Parameters.Select(parameter => LoggerTypes.OwnerOf(parameter.Type)).FirstOrDefault(owner => owner is ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method }) is { } given)
            {
                return given;
            }
        }

        return null;
    }

    // The owner of the loggers a delegate is called with, for a log method that is passed as one.
    private ITypeSymbol? OwnerOfDelegate(SemanticModel model, SyntaxNode method)
    {
        var type = model.GetTypeInfo(method, cancellationToken).ConvertedType;
        if (type is not INamedTypeSymbol { DelegateInvokeMethod: not null } && method.Parent is ArgumentSyntax { Parent: BaseArgumentListSyntax { Parent: { } call } list } argument)
        {
            var called = model.GetSymbolInfo(call, cancellationToken);
            var position = list.Arguments.IndexOf(argument);
            type = called.CandidateSymbols.Append(called.Symbol).OfType<IMethodSymbol>()
                .SelectMany(candidate => candidate.Parameters.Where(parameter => argument.NameColon is { Name.Identifier.ValueText: var written }
                    ? string.Equals(parameter.Name, written, System.StringComparison.Ordinal)
                    : parameter.Ordinal == position))
                .Select(parameter => parameter.Type)
                .FirstOrDefault(candidate => candidate is INamedTypeSymbol { DelegateInvokeMethod: not null });
        }

        return (type as INamedTypeSymbol)?.DelegateInvokeMethod?.Parameters.Select(parameter => LoggerTypes.OwnerOf(parameter.Type)).FirstOrDefault(owner => owner is not null);
    }

    // The owner of a logger that is passed. The null logger with none takes the class that passes it.
    private ITypeSymbol? OwnerOf(DocumentId document, SemanticModel model, ExpressionSyntax logger)
    {
        if (LoggerTypes.OwnerOf(model.GetTypeInfo(logger, cancellationToken).Type) is { } owner)
        {
            return owner;
        }

        if (!LoggerTypes.IsPlainNullLogger(model.GetSymbolInfo(logger, cancellationToken).Symbol) || LoggerTypes.NullLoggerName(logger) is not { } word)
        {
            return null;
        }

        // In a static class, the owner its method is given.
        var passing = DeclarationPass.Enclosing(model, logger.SpanStart, cancellationToken) is { } enclosing ? enclosing : Given(model, logger.SpanStart);
        if (passing is not null)
        {
            Edits.Insert(document, word.Span.End, "<" + DeclarationPass.TextOf(passing, model, word.SpanStart, cancellationToken) + ">");
        }

        return passing;
    }
}

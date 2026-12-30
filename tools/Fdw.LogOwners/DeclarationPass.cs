using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;

namespace Fdw.LogOwners;

/// <summary>The first pass: every logger takes the type of its owner, and every Log class becomes generic over its own.</summary>
internal sealed class DeclarationPass(Solution solution, SlotCollector slots, CancellationToken cancellationToken)
{
    private const string MethodOwner = "TOwner";

    /// <summary>Gets the changes.</summary>
    public DocumentEdits Edits { get; } = new();

    /// <summary>Gets what the pass could not write, one line each.</summary>
    public List<string> Left { get; } = [];

    /// <summary>Makes the changes.</summary>
    public async Task Run(CancellationToken cancellationToken)
    {
        foreach (var group in slots.Groups)
        {
            foreach (var slot in group.Slots)
            {
                await Write(group, slot, cancellationToken).ConfigureAwait(false);
            }
        }

        foreach (var use in slots.Uses)
        {
            await Write(use, cancellationToken).ConfigureAwait(false);
        }

        foreach (var use in slots.NullLoggers)
        {
            await Write(use, cancellationToken).ConfigureAwait(false);
        }

        foreach (var call in slots.Calls)
        {
            await Write(call, cancellationToken).ConfigureAwait(false);
        }

        foreach (var document in solution.Projects.SelectMany(project => project.Documents))
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root && root.DescendantNodes().OfType<AttributeSyntax>().Any(IsMessageLogging))
            {
                await WriteLogClasses(document, root, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>The text of <paramref name="owner"/> at a place, as short as the usings there allow.</summary>
    /// <param name="owner">The class.</param>
    /// <param name="model">The model of the document.</param>
    /// <param name="position">The place.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static string TextOf(ITypeSymbol owner, SemanticModel model, int position, CancellationToken cancellationToken) =>
        (SymbolFinder.FindSimilarSymbols(owner, model.Compilation, cancellationToken).FirstOrDefault() is { } here ? here : owner)
        .WithNullableAnnotation(NullableAnnotation.None)
        .ToMinimalDisplayString(model, position);

    /// <summary>The class that a place is in, as the owner of what it logs; <see langword="null"/> in a static class.</summary>
    /// <param name="model">The model of the document.</param>
    /// <param name="position">The place.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static INamedTypeSymbol? Enclosing(SemanticModel model, int position, CancellationToken cancellationToken)
    {
        for (var above = model.GetEnclosingSymbol(position, cancellationToken); above is not null; above = above.ContainingSymbol)
        {
            if (above is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } type)
            {
                return type.IsStatic ? null : type;
            }
        }

        return null;
    }

    /// <summary>
    /// The class whose own a logger is that a static class reads from one, such as <c>context.Logger</c>; <see langword="null"/> when an interface or a static class has it.
    /// </summary>
    /// <param name="model">The model of the document.</param>
    /// <param name="logger">The expression that gives the logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static INamedTypeSymbol? Holder(SemanticModel model, ExpressionSyntax logger, CancellationToken cancellationToken) =>
        logger is MemberAccessExpressionSyntax { Expression: var holder } && model.GetTypeInfo(holder, cancellationToken).Type is INamedTypeSymbol { IsStatic: false, TypeKind: TypeKind.Class or TypeKind.Struct } type
            ? type
            : null;

    private static bool IsMessageLogging(AttributeSyntax attribute) => attribute.Name.ToString() is "MessageLogging" or "Fdw.MessageLogging.MessageLogging";

    private async Task Write(SlotGroup group, Slot slot, CancellationToken cancellationToken)
    {
        if (slot.TypeName is not { } name || !group.Needed)
        {
            return;
        }

        if (group.Written is not { } owner)
        {
            // A class that reads a plain logger hands it over to itself. A static class cannot: it is no type argument.
            if (group.Outside is not null || slot.Symbol.ContainingType is not { IsStatic: true })
            {
                return;
            }

            Left.Add(SlotCollector.Place(name) + " " + slot.Symbol.ToDisplayString() + ": " + group.Reason +
                string.Concat(group.NotGeneric.Concat(group.Unread).Distinct(StringComparer.Ordinal).Take(4).Select(place => "; " + place)));
            return;
        }

        if (owner.Type is { } type)
        {
            var model = (await solution.GetDocument(slot.Document)!.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))!;
            Edits.Insert(slot.Document, name.Span.End, "<" + TextOf(type, model, name.SpanStart, cancellationToken) + ">");
            return;
        }

        Edits.Insert(slot.Document, name.Span.End, "<" + MethodOwner + ">");
        if (name.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { } method && slot.Method is not null)
        {
            TypeParameters.Add(Edits, slot.Document, method, method.Identifier, method.TypeParameterList, MethodOwner, "The class whose logger is passed.");
        }
    }

    private Owner? WrittenOwner(string? key) => key is null ? null : slots.GroupOf(key)?.Written;

    // A logger that has a type today keeps it; a plain one has the type of the slot it is read from.
    private Owner? WrittenOwner(LoggerUse? use) => use is { Typed: { } typed } ? typed : WrittenOwner(use?.From);

    // The owner where a logger is passed to: that of the slot, or the one a package's member takes. A use has one of the two, or neither.
    private Owner? Taken(string? target, Owner? wanted) => target is null ? wanted : WrittenOwner(target);

    private async Task Write(LoggerUse use, CancellationToken cancellationToken)
    {
        if (Taken(use.Target, use.Wanted) is not { } target || (WrittenOwner(use) is { } source && target.Takes(source)))
        {
            return;
        }

        if (await TextAt(use.Document, use.Syntax, target.Type is null ? null : target, use.Inside, cancellationToken).ConfigureAwait(false) is not { } owner)
        {
            Left.Add(SlotCollector.Place(use.Syntax) + " " + use.Syntax + ": no class here can be its owner");
            return;
        }

        var model = (await solution.GetDocument(use.Document)!.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))!;
        Handover.Write(Edits, use.Document, use.Syntax, owner, model.GetTypeInfo(use.Syntax, cancellationToken).Nullability.FlowState == NullableFlowState.MaybeNull);
    }

    private async Task Write(NullLoggerUse use, CancellationToken cancellationToken)
    {
        var target = Taken(use.Target, use.Wanted);
        var beside = WrittenOwner(use.Beside);
        if (use is { Target: null, Wanted: null } ? beside is null : target is null)
        {
            return;
        }

        // Beside a logger it has that one's owner, unless that one is handed over to the class the slot belongs to.
        var owner = beside is not null && (target is null || target.Takes(beside)) ? beside : target is { Type: null } ? null : target;
        if (await TextAt(use.Document, use.TypeName, owner, use.Inside, cancellationToken).ConfigureAwait(false) is not { } text)
        {
            Left.Add(SlotCollector.Place(use.TypeName) + " the null logger: nothing here is its owner");
            return;
        }

        Edits.Insert(use.Document, use.TypeName.Span.End, "<" + text + ">");
    }

    private async Task Write(OwnerCall call, CancellationToken cancellationToken)
    {
        if (WrittenOwner(call.Target) is not { Type: null })
        {
            return;
        }

        if (await TextAt(call.Document, call.Name, WrittenOwner(call.Logger), null, cancellationToken).ConfigureAwait(false) is not { } text ||
            call.Method.TypeArguments.Any(argument => argument.IsAnonymousType || argument.TypeKind == TypeKind.Error))
        {
            Left.Add(SlotCollector.Place(call.Name) + " " + call.Name + ": its type arguments cannot be written");
            return;
        }

        if (call.Name is GenericNameSyntax { TypeArgumentList: var written })
        {
            Edits.Insert(call.Document, written.GreaterThanToken.SpanStart, ", " + text);
            return;
        }

        var model = (await solution.GetDocument(call.Document)!.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))!;
        var arguments = call.Method.TypeArguments.Select(argument => argument.ToMinimalDisplayString(model, call.Name.SpanStart)).Append(text);
        Edits.Insert(call.Document, call.Name.Span.End, "<" + string.Join(", ", arguments) + ">");
    }

    // An owner as a place writes it, or the class the place is in when there is none; null when neither can be written there.
    private async Task<string?> TextAt(DocumentId document, ExpressionSyntax place, Owner? owner, INamedTypeSymbol? inside, CancellationToken cancellationToken)
    {
        if (owner is { Type: null })
        {
            return MethodOwner;
        }

        var model = (await solution.GetDocument(document)!.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))!;
        var enclosing = Enclosing(model, place.SpanStart, cancellationToken);
        if (owner is null && enclosing is null)
        {
            // A static class is no type argument: the owner is the one its method is given, or the class whose logger it reads.
            if (IsGivenAnOwner(model, place.SpanStart))
            {
                return MethodOwner;
            }

            enclosing = Holder(model, place, cancellationToken);
        }

        return (owner?.Type is { } type ? At(type, inside, enclosing) : enclosing) is { } written ? TextOf(written, model, place.SpanStart, cancellationToken) : null;
    }

    private bool IsGivenAnOwner(SemanticModel model, int position)
    {
        for (var above = model.GetEnclosingSymbol(position, cancellationToken); above is not null and not INamedTypeSymbol; above = above.ContainingSymbol)
        {
            if (above is IMethodSymbol method && method.Parameters.Any(parameter => slots.GroupOf(parameter)?.Written is { Type: null }))
            {
                return true;
            }
        }

        return false;
    }

    // The class as a place can write it: one that is constructed with a type parameter is written as the class there that is it, or derives from it.
    private static ITypeSymbol? At(ITypeSymbol type, INamedTypeSymbol? inside, INamedTypeSymbol? enclosing)
    {
        if (!OwnerResolver.HasTypeParameter(type))
        {
            return type;
        }

        foreach (var start in new[] { inside, enclosing })
        {
            for (var above = start; above is not null; above = above.BaseType)
            {
                if (string.Equals(Owner.KeyOf(above.OriginalDefinition), Owner.KeyOf(type.OriginalDefinition), StringComparison.Ordinal))
                {
                    return above;
                }
            }
        }

        return type is ITypeParameterSymbol ? type : null;
    }

    private async Task WriteLogClasses(Document document, SyntaxNode root, CancellationToken cancellationToken)
    {
        var model = (await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))!;
        foreach (var type in root.DescendantNodes().OfType<TypeDeclarationSyntax>().Where(type => model.GetDeclaredSymbol(type, cancellationToken) is { Arity: 0 } symbol && LoggerTypes.IsLogClass(symbol)))
        {
            TypeParameters.Add(Edits, document.Id, type, type.Identifier, type.TypeParameterList, "T", "The class that logs.");
            foreach (var name in type.Members.OfType<MethodDeclarationSyntax>().SelectMany(method => method.ParameterList.Parameters)
                .SelectMany(parameter => parameter.Type is { } written ? written.DescendantNodesAndSelf().OfType<SimpleNameSyntax>() : [])
                .Where(name => string.Equals(name.Identifier.ValueText, "ILogger", StringComparison.Ordinal)))
            {
                Edits.Replace(document.Id, name.Span, "ILogger<T>");
            }
        }
    }
}

using System;
using System.Collections.Immutable;
using System.Linq;
using Fdw.Collections.SourceGenerators.Shared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.Collections.SourceGenerators;

/// <summary>
/// Reports two [MessageOption] types of one collection that declare one Id or name (FDW-3478). It writes no source.
/// </summary>
[Generator]
public sealed class MessageOptionGenerator : IIncrementalGenerator
{
    private const string MessageOptionAttributeName = "Fdw.Messages.Attributes.MessageOptionAttribute";

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var options = context.SyntaxProvider.ForAttributeWithMetadataName(
            MessageOptionAttributeName,
            static (node, _) => node is ClassDeclarationSyntax,
            static (attributed, _) => (
                Option: (INamedTypeSymbol)attributed.TargetSymbol,
                Collection: (ITypeSymbol?)attributed.Attributes[0].ConstructorArguments.Select(argument => argument.Value).OfType<ITypeSymbol>().FirstOrDefault()));

        context.RegisterSourceOutput(
            options.Collect().Combine(context.CompilationProvider),
            static (production, input) => Report(production, input.Left, input.Right));
    }

    private static void Report(
        SourceProductionContext context,
        ImmutableArray<(INamedTypeSymbol Option, ITypeSymbol? Collection)> options,
        Compilation compilation)
    {
        var collections = options
            .Where(option => option.Collection is not null)
            .Select(option => (
                Collection: option.Collection!.ToDisplayString(),
                Type: option.Option.ToDisplayString(),
                Declared: DeclaredIdReader.ReadIdAndName(option.Option, compilation)))
            .GroupBy(option => option.Collection, StringComparer.Ordinal);

        foreach (var collection in collections)
        {
            foreach (var duplicate in collection
                .Where(option => option.Declared.Id is not null)
                .GroupBy(option => option.Declared.Id!, StringComparer.Ordinal)
                .Where(group => group.Count() > 1))
            {
                ReportDuplicate(context, collection.Key, "Id", duplicate.Key, duplicate.Select(option => option.Type));
            }

            foreach (var duplicate in collection
                .Where(option => option.Declared.Name is not null)
                .GroupBy(option => option.Declared.Name!, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1))
            {
                ReportDuplicate(context, collection.Key, "Name", duplicate.Key, duplicate.Select(option => option.Type));
            }

            foreach (var option in collection.Where(option => option.Declared.Problem is not null))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    TypeCollectionGeneratorDiagnostics.DeclaredIdUnreadable,
                    Location.None,
                    collection.Key,
                    option.Type,
                    option.Declared.Problem));
            }
        }
    }

    private static void ReportDuplicate(
        SourceProductionContext context,
        string collection,
        string property,
        string value,
        System.Collections.Generic.IEnumerable<string> types) =>
        context.ReportDiagnostic(Diagnostic.Create(
            TypeCollectionGeneratorDiagnostics.DuplicateLookupValue,
            Location.None,
            collection,
            property,
            value,
            string.Join(", ", types)));
}

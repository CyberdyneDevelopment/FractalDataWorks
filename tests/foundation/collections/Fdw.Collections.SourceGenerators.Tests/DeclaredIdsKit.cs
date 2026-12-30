using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Fdw.Collections.SourceGenerators.Tests;

/// <summary>
/// What the tests of DeclaredTypeOptionIdsGenerator share: the generator, the attribute it emits, and how to read an emitted
/// assembly's attributes as text.
/// </summary>
/// <remarks>
/// The generator is made by its name, not by <c>new</c>: the tests were written before the class, and a test that names a type that
/// does not exist is a build error that hides every other result of the round. By name, each of them fails on its own.
/// </remarks>
internal static class DeclaredIdsKit
{
    /// <summary>The metadata name of the attribute the generator emits.</summary>
    public const string AttributeName = "Fdw.Collections.Attributes.DeclaredTypeOptionIdAttribute";

    /// <summary>The name of the file the generator emits, one to an assembly.</summary>
    public const string HintName = "DeclaredTypeOptionIds.g.cs";

    private const string GeneratorName = "Fdw.Collections.SourceGenerators.DeclaredTypeOptionIdsGenerator";

    /// <summary>A new generator.</summary>
    public static IIncrementalGenerator Generator() =>
        typeof(TypeCollectionGenerator).Assembly.GetType(GeneratorName) is { } type
            ? Activator.CreateInstance(type) as IIncrementalGenerator
                ?? throw new InvalidOperationException($"{GeneratorName} is not an IIncrementalGenerator.")
            : throw new InvalidOperationException($"{GeneratorName} does not exist in {typeof(TypeCollectionGenerator).Assembly.GetName().Name}.");

    /// <summary>
    /// The assembly attributes <paramref name="output"/> carries from the generator, as <c>Collection|Name|Id</c>, in the order the
    /// generator wrote them; the Id is empty where the attribute states none.
    /// </summary>
    public static IReadOnlyList<string> Published(Compilation output) =>
    [
        .. output.Assembly.GetAttributes()
            .Where(attribute => string.Equals(attribute.AttributeClass?.ToDisplayString(), AttributeName, StringComparison.Ordinal))
            .Select(Describe),
    ];

    /// <summary>The text of every file the generator emitted, in the order of its hint names, each headed by its name.</summary>
    public static string GeneratedText(Compilation output) =>
        string.Join(
            "\n----\n",
            output.SyntaxTrees
                .Where(tree => tree.FilePath.Contains(".g.cs", StringComparison.Ordinal))
                .OrderBy(tree => tree.FilePath, StringComparer.Ordinal)
                .Select(tree => Path.GetFileName(tree.FilePath) + "\n" + tree.GetText()));

    /// <summary>The text of the files other than the one this generator emits.</summary>
    public static string TextOfOtherGenerators(Compilation output) =>
        string.Join(
            "\n----\n",
            output.SyntaxTrees
                .Where(tree => tree.FilePath.Contains(".g.cs", StringComparison.Ordinal)
                    && !string.Equals(Path.GetFileName(tree.FilePath), HintName, StringComparison.Ordinal))
                .OrderBy(tree => tree.FilePath, StringComparer.Ordinal)
                .Select(tree => Path.GetFileName(tree.FilePath) + "\n" + tree.GetText()));

    /// <summary>The files <paramref name="output"/> holds that the generator emitted.</summary>
    public static int FilesEmitted(Compilation output) =>
        output.SyntaxTrees.Count(tree => string.Equals(Path.GetFileName(tree.FilePath), HintName, StringComparison.Ordinal));

    /// <summary>A diagnostic that says a generator threw: the driver reports it only as a warning.</summary>
    public static bool Failed(Diagnostic diagnostic) =>
        string.Equals(diagnostic.Id, "CS8784", StringComparison.Ordinal) || string.Equals(diagnostic.Id, "CS8785", StringComparison.Ordinal);

    private static string Describe(AttributeData attribute)
    {
        var collection = attribute.ConstructorArguments is [{ Value: ITypeSymbol type }, ..] ? type.ToDisplayString() : "?";
        var name = attribute.ConstructorArguments is [_, { Value: string text }, ..] ? text : "?";
        var id = attribute.NamedArguments
            .Where(argument => string.Equals(argument.Key, "Id", StringComparison.Ordinal))
            .Select(argument => argument.Value.Value?.ToString())
            .FirstOrDefault() ?? string.Empty;
        return $"{collection}|{name}|{id}";
    }
}

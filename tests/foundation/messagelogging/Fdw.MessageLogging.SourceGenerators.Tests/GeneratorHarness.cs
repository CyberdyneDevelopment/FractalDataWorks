using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Fdw.MessageLogging.Generators.Tests;

/// <summary>
/// Runs the real <see cref="LoggerMessageGenerator"/> over source text through <see cref="CSharpGeneratorDriver"/>, against
/// the assemblies this test host itself loads (the BCL, Fdw.Messages, Fdw.MessageLogging.Abstractions and
/// Microsoft.Extensions.Logging.Abstractions).
/// </summary>
internal static class GeneratorHarness
{
    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Preview);

    private static readonly ImmutableArray<MetadataReference> PlatformReferences = LoadPlatformReferences();

    /// <summary>Compiles <paramref name="source"/> as one assembly and runs the generator over it.</summary>
    public static GeneratorRun Run(string source)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            "GeneratorHarnessAssembly",
            [CSharpSyntaxTree.ParseText(source, ParseOptions, "Log.cs")],
            PlatformReferences,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
                generators: [new LoggerMessageGenerator().AsSourceGenerator()],
                parseOptions: ParseOptions)
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out ImmutableArray<Diagnostic> diagnostics);

        GeneratorRunResult result = driver.GetRunResult().Results.Single();
        return new GeneratorRun(diagnostics, result.GeneratedSources, output);
    }

    private static ImmutableArray<MetadataReference> LoadPlatformReferences()
    {
        string trusted = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string
            ?? throw new InvalidOperationException("The test host lists no trusted platform assemblies to compile against.");
        return [.. trusted.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))];
    }
}

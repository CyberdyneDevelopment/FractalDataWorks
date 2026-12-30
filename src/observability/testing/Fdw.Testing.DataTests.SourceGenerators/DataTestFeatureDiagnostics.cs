using Microsoft.CodeAnalysis;

namespace Fdw.Testing.DataTests.SourceGenerators;

/// <summary>What the generator reports on a build.</summary>
internal static class DataTestFeatureDiagnostics
{
    private const string Category = "Fdw.DataTests";

    public static readonly DiagnosticDescriptor NotGherkin = new(
        "FDWDT001", "A listed feature file is not Gherkin", "{0} is not Gherkin: {1}", Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor SettingNotStated = new(
        "FDWDT002", "A setting the generator reads is not stated", "The MSBuild property '{0}' is not stated, so no test is generated from {1}",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor NotASchema = new(
        "FDWDT004", "A listed configurationSchema.json cannot be read", "{0} cannot be read as a configuration schema: {1}", Category,
        DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor EntryIncomplete = new(
        "FDWDT005", "An entry of a listed configurationSchema.json is not complete", "{0}: {1} {2}, so no test is generated from the file", Category,
        DiagnosticSeverity.Error, isEnabledByDefault: true);
}

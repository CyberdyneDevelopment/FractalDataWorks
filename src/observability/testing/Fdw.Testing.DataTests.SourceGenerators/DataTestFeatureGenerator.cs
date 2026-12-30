using System;
using System.Text;
using Gherkin;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Fdw.Testing.DataTests.SourceGenerators;

/// <summary>Emits one xUnit test per scenario and Examples row of each .feature file listed as an AdditionalFile (FDW-9694).</summary>
[Generator]
public sealed class DataTestFeatureGenerator : IIncrementalGenerator
{
    private const string Extension = ".feature";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var features = context.AdditionalTextsProvider
            .Where(file => file.Path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase));
        context.RegisterSourceOutput(features.Combine(context.AnalyzerConfigOptionsProvider), (output, input) => Emit(output, input.Left, input.Right));
    }

    private static void Emit(SourceProductionContext output, AdditionalText file, AnalyzerConfigOptionsProvider options)
    {
        var settings = DataTestFeatureSettings.From(options.GlobalOptions);
        if (settings.NotStated.Length > 0)
        {
            output.ReportDiagnostic(Diagnostic.Create(DataTestFeatureDiagnostics.SettingNotStated, Location.None, settings.NotStated, file.Path));
            return;
        }

        var text = file.GetText(output.CancellationToken)?.ToString() ?? string.Empty;
        var uri = settings.UriOf(file.Path);
        var className = DataTestFeatureSource.Identifier(uri.Substring(0, uri.Length - Extension.Length)) + "Tests";
        try
        {
            var tests = DataTestOutline.Read(text, settings.Language);
            if (tests.Count == 0) return;

            output.AddSource(className + ".g.cs", SourceText.From(DataTestFeatureSource.Write(settings, uri, className, text, tests), Encoding.UTF8));
        }
        catch (ParserException ex)
        {
            output.ReportDiagnostic(Diagnostic.Create(DataTestFeatureDiagnostics.NotGherkin, Location.None, file.Path, ex.Message));
        }
    }
}

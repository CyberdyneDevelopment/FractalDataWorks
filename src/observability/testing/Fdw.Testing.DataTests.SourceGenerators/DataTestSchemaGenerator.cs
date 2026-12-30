using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Fdw.Testing.DataTests.SourceGenerators;

/// <summary>
/// Emits the tests of the definitions a package ships (FDW-9948): for each container of a <c>configurationSchema.json</c> listed as an
/// AdditionalFile, a test class with one test for each key that promises something and one for each required field.
/// </summary>
/// <remarks>
/// Each container is a feature of its own, run as a listed .feature file is. One feature for the whole file would have every test read all of it.
/// </remarks>
[Generator]
public sealed class DataTestSchemaGenerator : IIncrementalGenerator
{
    private const string FileName = "configurationSchema.json";
    private const string Extension = ".json";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var schemas = context.AdditionalTextsProvider
            .Where(file => string.Equals(Path.GetFileName(file.Path), FileName, StringComparison.OrdinalIgnoreCase));
        context.RegisterSourceOutput(schemas.Combine(context.AnalyzerConfigOptionsProvider), (output, input) => Emit(output, input.Left, input.Right));
    }

    private static void Emit(SourceProductionContext output, AdditionalText file, AnalyzerConfigOptionsProvider options)
    {
        var settings = DataTestFeatureSettings.From(options.GlobalOptions);
        if (settings.NotStated.Length > 0)
        {
            output.ReportDiagnostic(Diagnostic.Create(DataTestFeatureDiagnostics.SettingNotStated, Location.None, settings.NotStated, file.Path));
            return;
        }

        try
        {
            var schema = DataTestSchema.Read(file.GetText(output.CancellationToken)?.ToString() ?? string.Empty);
            foreach (var problem in schema.Problems)
                output.ReportDiagnostic(Diagnostic.Create(DataTestFeatureDiagnostics.EntryIncomplete, Location.None, file.Path, problem.Entry, problem.Reason));
            if (schema.Problems.Count == 0) Emit(output, schema, settings, file.Path);
        }
        catch (XmlException ex)
        {
            output.ReportDiagnostic(Diagnostic.Create(DataTestFeatureDiagnostics.NotASchema, Location.None, file.Path, ex.Message));
        }
        catch (FormatException ex)
        {
            output.ReportDiagnostic(Diagnostic.Create(DataTestFeatureDiagnostics.NotASchema, Location.None, file.Path, ex.Message));
        }
    }

    private static void Emit(SourceProductionContext output, DataTestSchema schema, DataTestFeatureSettings settings, string path)
    {
        var uri = settings.UriOf(path);
        var classes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var container in schema.Containers)
        {
            output.CancellationToken.ThrowIfCancellationRequested();
            var text = DataTestSchemaFeature.Write(schema, container, uri);
            if (text.Length == 0) continue;

            var feature = string.Concat(uri.Substring(0, uri.Length - Extension.Length), "/", container.Address);
            var className = DataTestFeatureSource.Identifier(feature) + "Tests";
            if (!classes.Add(className))
            {
                output.ReportDiagnostic(Diagnostic.Create(
                    DataTestFeatureDiagnostics.EntryIncomplete, Location.None, path, $"the container '{container.Address}'",
                    $"gives the test class {className}, which another container gives too"));
                continue;
            }

            output.AddSource(
                className + ".g.cs",
                SourceText.From(DataTestFeatureSource.Write(settings, feature, className, text, DataTestOutline.Read(text, settings.Language)), Encoding.UTF8));
        }
    }
}

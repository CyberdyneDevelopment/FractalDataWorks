using Microsoft.CodeAnalysis;

namespace Fdw.Roslyn.Commands.Tests;

/// <summary>
/// A solution of one document compiled against the real <c>Fdw.Results</c> assemblies, for the translators that look for the result types.
/// Why the real ones (FDW-10072): the translators looked for the 1.x result interface and found nothing once the code moved to the unions; a test on
/// types of its own would not have noticed.
/// </summary>
internal static class ResultTranslatorSolution
{
    // The assemblies this test process runs on: the framework's and Fdw's.
    public static Solution Of(string source)
    {
        var project = ProjectId.CreateNewId();
        return new AdhocWorkspace().CurrentSolution
            .AddProject(project, "Orders", "Orders", LanguageNames.CSharp)
            .WithProjectMetadataReferences(project, ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
                .Split(Path.PathSeparator)
                .Select(path => MetadataReference.CreateFromFile(path)))
            .AddDocument(DocumentId.CreateNewId(project), "Orders.cs", source, filePath: "/repo/src/Orders.cs");
    }
}

using Fdw.Results;

namespace Fdw.Data.Importers.Abstractions.Tests.Steps;

/// <summary>
/// What one scenario holds between its steps: the importer, the source it is given and the result of checking the source. Reqnroll hands the same
/// instance to every step class of a scenario.
/// </summary>
internal sealed class ImporterScenario
{
    public TestSchemaImporter? Importer { get; set; }

    /// <summary>The source as the scenario gave it; null is a source with no value.</summary>
    public string? Source { get; set; }

    public IGenericResult<bool>? Checked { get; set; }
}

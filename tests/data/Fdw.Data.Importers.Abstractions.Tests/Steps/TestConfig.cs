namespace Fdw.Data.Importers.Abstractions.Tests.Steps;

/// <summary>The importer configuration type the test importer is declared with; no scenario reads it.</summary>
internal sealed class TestConfig
{
    public string Server { get; set; } = string.Empty;
}

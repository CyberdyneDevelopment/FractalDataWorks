using Fdw.Data.SchemaImporters.Abstractions;
using Fdw.Data.SchemaImporters.Abstractions.Configuration;
using Fdw.Results;
using Fdw.Services.Connections;

namespace Fdw.Data.Importers.Abstractions.Tests.Steps;

/// <summary>The smallest concrete schema importer, so the source check of the abstract base can be called. No scenario calls its Import.</summary>
internal sealed class TestSchemaImporter : SchemaImporterBase<TestConfig, DataStoreImplementationConfiguration>
{
    public TestSchemaImporter(string name)
        : base(name, "Test schema importer", "SqlServer")
    {
    }

    public override Task<Result<DataStoreImplementationConfiguration>> Import(
        string source,
        SchemaImporterOptions options,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("No scenario imports a schema.");
}

using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.SchemaImporters.Abstractions.Configuration;
using Fdw.Configuration;
using Fdw.Results;

namespace Fdw.Data.SchemaImporters.Abstractions;

/// <summary>
/// Base interface for schema importers that discover schema from external sources.
/// Implementations discovered via [TypeOption(typeof(SchemaImporters))] attribute.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ISchemaImporter
{
    /// <summary>
    /// Gets the unique identifier for this importer.
    /// </summary>
    int Id { get; }

    /// <summary>
    /// Gets the name of this importer.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the description of this importer.
    /// </summary>
    string Description { get; }

    /// <summary>
    /// Gets the data store type this importer works with.
    /// </summary>
    string DataStoreType { get; }

    /// <summary>
    /// Imports schema from the specified source and returns a discovered DataStore configuration.
    /// </summary>
    /// <param name="source">The source to import from (connection string, URL, file path).</param>
    /// <param name="options">The import options; the caller states them.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The discovered data store configuration, with its paths, containers and fields, or a failure result.
    /// </returns>
    Task<Result<IImplementationConfiguration>> Import(
        string source,
        SchemaImporterOptions options,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates that the source is accessible and can be imported.
    /// </summary>
    Task<Result<bool>> Validate(
        string source,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Schema importer with a strongly-typed importer configuration and data store configuration.
/// </summary>
/// <typeparam name="TConfiguration">The importer's strongly-typed configuration type.</typeparam>
/// <typeparam name="TDataStore">The data store configuration the importer returns.</typeparam>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ISchemaImporter<TConfiguration, TDataStore> : ISchemaImporter
    where TConfiguration : class
    where TDataStore : class, IImplementationConfiguration
{
    /// <summary>
    /// Imports schema and returns the discovered DataStore configuration.
    /// </summary>
    new Task<Result<TDataStore>> Import(
        string source,
        SchemaImporterOptions options,
        CancellationToken cancellationToken = default);
}

using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Configuration;
using Fdw.Data.SchemaImporters.Abstractions.Configuration;
using Fdw.Data.SchemaImporters.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.SchemaImporters.Abstractions;

/// <summary>
/// Base class for schema importer implementations.
/// </summary>
/// <typeparam name="TConfig">The strongly-typed importer configuration type.</typeparam>
/// <typeparam name="TDataStore">The data store configuration the importer returns.</typeparam>
public abstract class SchemaImporterBase<TConfig, TDataStore> : TypeOptionBase<SchemaImporterBase<TConfig, TDataStore>>, ISchemaImporter<TConfig, TDataStore>
    where TConfig : class
    where TDataStore : class, IImplementationConfiguration
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SchemaImporterBase{TConfig, TDataStore}"/> class.
    /// </summary>
    /// <param name="name">Name of this importer.</param>
    /// <param name="description">Description of what this importer does.</param>
    /// <param name="dataStoreType">Type of DataStore this importer targets.</param>
    /// <param name="logger">The logger the importer writes its refusals to; a null logger writes nowhere.</param>
    protected SchemaImporterBase(string name, string description, string dataStoreType, ILogger? logger = null)
        : base(name, configurationKey: $"SchemaImporters:{name}", displayName: name, description: description, category: dataStoreType)
    {
        DataStoreType = dataStoreType;
        Logger = logger ?? NullLogger.Instance;
    }

    /// <summary>Gets the logger the importer writes its refusals to.</summary>
    protected ILogger Logger { get; }

    /// <inheritdoc/>
    public string DataStoreType { get; }

    /// <summary>
    /// Implements the schema import logic. Derived classes must implement this.
    /// Returns the discovered data store configuration with its paths, containers, and fields.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<TDataStore>> Import(
        string source,
        SchemaImporterOptions options,
        CancellationToken cancellationToken = default);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IImplementationConfiguration>> ISchemaImporter.Import(string source, SchemaImporterOptions options, CancellationToken cancellationToken)
        => (await Import(source, options, cancellationToken).ConfigureAwait(false)).As<TDataStore, IImplementationConfiguration>();

    /// <summary>
    /// Validates the source. Default implementation checks for null/empty.
    /// Override to add source-specific validation.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<bool>> Validate(
        string source,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return Task.FromResult<Result<bool>>(Failure.From(SchemaImporterResultCodes.ByName("SourceRequired"), Logger));
        }

        return Task.FromResult(Result<bool>.Succeeded(true));
    }
}

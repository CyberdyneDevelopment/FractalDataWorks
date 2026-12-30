using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Data.DataStores.SqlServer.Catalog;
using Fdw.Data.DataStores.SqlServer.Logging;
using Fdw.Data.SchemaImporters.Abstractions;
using Fdw.Data.SchemaImporters.Abstractions.Configuration;
using Fdw.Results;
using Fdw.Services.Connections;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.DataStores.SqlServer;

/// <summary>
/// Imports the schema of a SQL Server database as a discovered <see cref="DataStoreImplementationConfiguration"/>: a path per schema, a container per
/// table, view and procedure, and a field per column or parameter (FDW-5951; before it, this importer opened SQL Server itself with SqlClient).
/// </summary>
/// <remarks>
/// <para>
/// <c>source</c> is the NAME of a configured connection, never a connection string. The importer resolves it with the
/// <see cref="Fdw.Services.Connections.Abstractions.IDataConnectionProvider"/> in <see cref="SchemaImporterOptions.ConnectionProvider"/> and reads the
/// catalog through that connection (<see cref="SqlServerCatalogImporter"/>); it opens nothing itself. A source that is empty or is a connection string,
/// options with no provider, and a name that resolves to no connection are each refused with their own message; a failure of the provider keeps its cause.
/// </para>
/// <para>
/// The importer does not check what kind of connection it was given: a connection declares no kind. A connection of another engine cannot answer the SQL
/// Server catalog, so its first catalog read fails and that failure is the import's: it is never an empty store.
/// </para>
/// <para>
/// A failed catalog read fails the import. The SqlClient importer carried on after some failed reads (a view or procedure list became a warning and an
/// empty list, a table whose columns failed was skipped, a procedure whose parameters failed had no fields).
/// </para>
/// </remarks>
[TypeOption(typeof(SchemaImporters.Abstractions.SchemaImporters), "SqlServer")]
public sealed class SqlServerSchemaImporter : SchemaImporterBase<SqlServerConfiguration, DataStoreImplementationConfiguration>
{
    private readonly ILogger<SqlServerSchemaImporter> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SqlServerSchemaImporter"/> class without a logger. The
    /// registration module initializer builds registered options through this constructor.
    /// </summary>
    public SqlServerSchemaImporter()
        : this(null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SqlServerSchemaImporter"/> class.
    /// </summary>
    /// <param name="logger">Logger instance for diagnostic output.</param>
    public SqlServerSchemaImporter(ILogger<SqlServerSchemaImporter>? logger)
        : base(
            name: "SqlServer",
            description: "Imports schema from SQL Server databases through a configured connection",
            dataStoreType: "SqlServer",
            logger: logger)
    {
        _logger = logger ?? NullLogger<SqlServerSchemaImporter>.Instance;
    }

    /// <inheritdoc/>
    /// <param name="source">The name of a configured connection.</param>
    /// <param name="options">The import options; <see cref="SchemaImporterOptions.ConnectionProvider"/> resolves <paramref name="source"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<DataStoreImplementationConfiguration>> Import(
        string source,
        SchemaImporterOptions options,
        CancellationToken cancellationToken = default)
    {
        var reader = await OpenReader(source, options, cancellationToken).ConfigureAwait(false);
        if (!reader.HasSucceeded(out var readerValue) || readerValue is not { } opened)
        {
            return reader.PassUp<DataStoreImplementationConfiguration>();
        }

        return await new SqlServerCatalogImporter(opened, null).Import(options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Validates the source with no options. <see cref="ISchemaImporter.Validate"/> carries none, so there is no provider to resolve a connection
    /// name with: it refuses, naming the missing provider. Use <see cref="Validate(string, SchemaImporterOptions, CancellationToken)"/>.
    /// </summary>
    /// <param name="source">The name of a configured connection.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result<bool>> Validate(
        string source,
        CancellationToken cancellationToken = default)
        => Validate(source, null, cancellationToken);

    /// <summary>
    /// Validates the source: it names a configured connection the options' provider resolves, and the catalog of that connection can be read.
    /// </summary>
    /// <param name="source">The name of a configured connection.</param>
    /// <param name="options">The options that carry the connection provider.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True, or the refusal or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<bool>> Validate(
        string source,
        SchemaImporterOptions? options,
        CancellationToken cancellationToken = default)
        => ValidateWith(source, options, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> ValidateWith(string source, SchemaImporterOptions? options, CancellationToken cancellationToken)
    {
        var reader = await OpenReader(source, options, cancellationToken).ConfigureAwait(false);
        if (!reader.HasSucceeded(out var readerValue) || readerValue is not { } opened)
        {
            return reader.PassUp<bool>();
        }

        return await new SqlServerCatalogImporter(opened, null).Validate(cancellationToken).ConfigureAwait(false);
    }

    // The source as a connection: refused when empty, when it is a connection string (it would carry a password to a log) and when the options carry
    // no provider; the provider's own failure passes up; a provider that answers no connection is refused naming the connection.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<SqlServerCatalogReader>> OpenReader(string source, SchemaImporterOptions? options, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return Failure.From(SqlServerImporterSourceLog<SqlServerSchemaImporter>.SourceNamesNoConnection(_logger));
        }

        if (source.Contains('=', StringComparison.Ordinal) || source.Contains(';', StringComparison.Ordinal))
        {
            return Failure.From(SqlServerImporterSourceLog<SqlServerSchemaImporter>.SourceIsAConnectionString(_logger));
        }

        if (options?.ConnectionProvider is not { } provider)
        {
            return Failure.From(SqlServerImporterSourceLog<SqlServerSchemaImporter>.NoConnectionProvider(_logger, source));
        }

        var resolved = await provider.Get(source, cancellationToken).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue))
        {
            return resolved.PassUp<SqlServerCatalogReader>();
        }

        if (resolvedValue is not { } connection)
        {
            return Failure.From(SqlServerImporterSourceLog<SqlServerSchemaImporter>.ConnectionResolvesToNone(_logger, source));
        }

        SqlServerImporterSourceLog<SqlServerSchemaImporter>.ConnectionResolved(_logger, source);
        return Result<SqlServerCatalogReader>.Succeeded(new SqlServerCatalogReader(connection, null));
    }
}

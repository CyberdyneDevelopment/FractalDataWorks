using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Conventions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Connections.MsSql.Authentication;
using Fdw.Services.Connections.MsSql.Limits;

namespace Fdw.Services.Connections.MsSql;

/// <summary>
/// Configuration for Microsoft SQL Server connections.
/// The MsSql implementation of the Connection domain (<see cref="IConnectionImplementationConfiguration"/>).
/// Persisted to <c>conn.MsSqlConnectionConfiguration</c> hanging from its <c>conn.Connection</c> domain row via <c>ConnectionRowId</c>.
/// </summary>
/// <remarks>
/// <para>
/// Configuration patterns: <b>Pattern A</b> (typed columns: Server, Database, Port, etc.) +
/// <b>Pattern B</b> (the implementation row: conn.MsSqlConnection.ConnectionId FK to conn.Connection.Id) +
/// <b>Pattern C</b> (PropertyCollection: <c>AdditionalProperties</c> dict bound via DataContainerKey seed row
/// <c>TypeId='PropertyCollection', Name='Authentication'</c> → child container conn.MsSqlAuthentication).
/// </para>
/// <para>
/// Saving through the Connection domain writes the <c>conn.Connection</c> domain row first, then this
/// row with <c>ConnectionRowId</c> set to the domain row's <c>RowId</c>.
/// </para>
/// </remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Connection", ServiceType = "MsSql")]
public partial class MsSqlConnectionConfiguration : IDatabaseConnectionConfiguration, ISlotPlaceholderConfiguration
{
    /// <inheritdoc/>
    // Why [NotStored]: a connection's description is a row of the descriptions table under the description type Connection, filled by the connection provider once for every
    // set it reads and written in the unit of the connection's save (FDW-6208); the column is gone from conn.Connection, so no read selects it and no save writes it.
    [NotStored]
    public string? Description { get; set; }

    /// <inheritdoc/>
    public DateTimeOffset CreateDate { get; set; }

    /// <inheritdoc/>
    public DateTimeOffset ModifyDate { get; set; }

    /// <inheritdoc/>
    public string? Environment { get; set; }

    /// <inheritdoc/>
    public Guid? SecretReferenceStatedBy { get; set; }

    /// <inheritdoc/>
    public Guid? OrganizationId { get; set; }

    /// <inheritdoc/>
    public bool HealthCheckEnabled { get; set; }

    /// <inheritdoc/>
    public bool HealthCheckOnStartup { get; set; }

    /// <inheritdoc/>
    public int? HealthCheckIntervalSeconds { get; set; }

    /// <inheritdoc/>
    [ValuesFrom(typeof(SchemaDiscoveryTypes))]
    public string SchemaDiscovery { get; set; } = string.Empty;

    /// <summary>Gets or sets the domain this implementation belongs to.</summary>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Domain { get; set; } = string.Empty;

    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Implementation { get; set; } = string.Empty;

    // ========================================
    // IGenericConfiguration — identity
    // ========================================

    /// <summary>
    /// Gets or sets the identifier (conn.MsSqlConnection.Id). The Connection domain stamps its domain row's Id here
    /// when it saves the pair.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name this configuration is resolved by.</summary>

    /// <summary>Gets or sets the name this configuration is resolved by.</summary>
    // Why it maps with no column of its own: the name is the domain's, and there is one
    // name for a configured member. The domain provider joins the domain row to this one,
    // and the join's result set is what carries it in.
    public string Name { get; set; } = string.Empty;


    #region SQL Server Specific Properties

    /// <summary>
    /// Gets or sets the SQL Server hostname or IP address.
    /// </summary>
    /// <remarks>
    /// FDW chooses no value for it: the connection states it, and the validator refuses an empty one (FDW-3580).
    /// </remarks>
    public string Server { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the database name. May state a slot placeholder <c>${name}</c>, filled where the connection is built (FDW-8433).
    /// </summary>
    public string Database { get; set; } = string.Empty;

    // Why explicit and [NotStored]: this declares which field may state a slot placeholder (FDW-8433); it is not a column of the row.
    [NotStored]
    IReadOnlyList<SlotPlaceholderField> ISlotPlaceholderConfiguration.SlotPlaceholderFields =>
        [new SlotPlaceholderField(nameof(Database), () => Database, value => Database = value)];

    ISlotPlaceholderConfiguration ISlotPlaceholderConfiguration.CopyForSlotValues() => (MsSqlConnectionConfiguration)MemberwiseClone();

    /// <summary>
    /// Gets or sets the SQL Server port.
    /// </summary>
    public int Port { get; set; }

    /// <summary>
    /// Gets or sets the SQL Server instance name (for named instances).
    /// </summary>
    public string? InstanceName { get; set; }

    /// <summary>
    /// Gets or sets the authentication type discriminator.
    /// </summary>
    /// <remarks>
    /// Why: empty string, never null, is the "not yet supplied" marker — never a chosen business
    /// default (no "WindowsAuth", no guessed auth method). MsSqlConnectionFactory already fails
    /// loud via <c>string.IsNullOrEmpty(authTypeName)</c> when this is empty.
    /// </remarks>
    [ValuesFrom(typeof(MsSqlAuthenticationTypes))]
    public string AuthenticationType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the authentication key-value configuration.
    /// </summary>
    /// <remarks>
    /// Populated by the gateway cascade from conn.MsSqlAuthentication (Wave 0.6 PropertyCollection).
    /// The binding is declared in a <c>data.DataContainerKey</c> seed row:
    /// <c>TypeId='PropertyCollection', Name='Authentication'</c>.
    /// [NotMapped] because the values live in the child KVP table, not a column on this row.
    /// The factory resolves the typed authentication instance via MsSqlAuthenticationTypes.ByName(AuthenticationType).
    /// </remarks>
    [NotMapped]
    [ConfigurationChildTable("MsSqlConnectionProperty")]
    public IDictionary<string, string?> AdditionalProperties { get; set; } = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the command timeout in seconds, or <see langword="null"/> when the connection states none (FDW-3284).
    /// </summary>
    /// <remarks>
    /// No number is assumed here or in the column. A connection that states none takes the default its connection type declares
    /// (<c>MsSqlConnectionType</c>'s DeclaredDefaults), which a host changes with <c>ServiceTypeDefaults.Override</c> before Register (FDW-4904). A create that leaves it out stores
    /// nothing (<see cref="ResolvedAtUseAttribute"/>), so the default is resolved each time the connection is built.
    /// </remarks>
    [ResolvedAtUse]
    public int? CommandTimeoutSeconds { get; set; }

    /// <inheritdoc/>
    public int MaxSerialInsert { get; set; }

    /// <inheritdoc/>
    public int? MaxParametersBeforeTempTable { get; set; }

    /// <summary>
    /// Gets or sets the connection timeout in seconds, or <see langword="null"/> when the connection states none (FDW-3580).
    /// </summary>
    /// <remarks>
    /// No number is assumed here or in the column. A connection that states none takes the default its connection type declares
    /// (<c>MsSqlConnectionType</c>'s DeclaredDefaults), which a host changes with <c>ServiceTypeDefaults.Override</c> before Register (FDW-4904). A create that leaves it out stores
    /// nothing (<see cref="ResolvedAtUseAttribute"/>), so the default is resolved each time the connection is built.
    /// </remarks>
    [ResolvedAtUse]
    public int? ConnectionTimeoutSeconds { get; set; }

    /// <summary>
    /// Gets or sets the longest the health probe's <c>SELECT 1</c> may run, in seconds, or <see langword="null"/> when the connection states none
    /// (FDW-4904).
    /// </summary>
    /// <remarks>
    /// Its own bound and not the command timeout: a connection may state a long command timeout for its work, and a probe of a server that does
    /// not answer must report it unhealthy promptly. A connection that states none takes the default its connection type declares
    /// (<c>MsSqlConnectionType</c>'s DeclaredDefaults), which a host changes with <c>ServiceTypeDefaults.Override</c> before Register; a create
    /// that leaves it out stores nothing (<see cref="ResolvedAtUseAttribute"/>).
    /// </remarks>
    [ResolvedAtUse]
    public int? ProbeTimeoutSeconds { get; set; }

    /// <summary>
    /// Gets or sets the longest the separate <c>sp_set_session_context</c> batch may run, in seconds, or <see langword="null"/> when the connection
    /// states none (FDW-4904): the batch a bulk copy, a stored procedure, a transaction or the probe runs before its own work.
    /// </summary>
    /// <remarks>
    /// Its own bound and not the command timeout: a batch that cannot land must fail fast however long the connection's work may run. A
    /// connection that states none takes the default its connection type declares (<c>MsSqlConnectionType</c>'s DeclaredDefaults), which a host
    /// changes with <c>ServiceTypeDefaults.Override</c> before Register; a create that leaves it out stores nothing
    /// (<see cref="ResolvedAtUseAttribute"/>). The batched path carries the keys inside the command it runs, and so takes that command's timeout.
    /// </remarks>
    [ResolvedAtUse]
    public int? SessionContextApplyTimeoutSeconds { get; set; }

    /// <summary>
    /// Gets or sets the rows a SQL Server bulk copy sends to the server in each batch, or <see langword="null"/> when the connection states none
    /// (FDW-4959).
    /// </summary>
    /// <remarks>
    /// A connection that states none takes the default its connection type declares (<c>MsSqlConnectionType</c>'s DeclaredDefaults), which a host
    /// changes with <c>ServiceTypeDefaults.Override</c> before Register; a create that leaves it out stores nothing
    /// (<see cref="ResolvedAtUseAttribute"/>).
    /// </remarks>
    [ResolvedAtUse]
    public int? BulkCopyBatchSize { get; set; }

    /// <summary>
    /// Gets or sets the longest a SQL Server bulk copy may run, in seconds, or <see langword="null"/> when the connection states none (FDW-4959).
    /// </summary>
    /// <remarks>
    /// Its own bound and not the command timeout: a bulk copy moves far more rows than one command. A connection that states none takes the
    /// default its connection type declares (<c>MsSqlConnectionType</c>'s DeclaredDefaults), which a host changes with
    /// <c>ServiceTypeDefaults.Override</c> before Register; a create that leaves it out stores nothing (<see cref="ResolvedAtUseAttribute"/>).
    /// </remarks>
    [ResolvedAtUse]
    public int? BulkCopyTimeoutSeconds { get; set; }

    /// <summary>
    /// Gets or sets whether a SQL Server bulk copy takes a table lock for its duration, or <see langword="null"/> when the connection states none
    /// (FDW-4959).
    /// </summary>
    /// <remarks>
    /// A table lock loads faster and blocks other writers of the table while it lasts. A connection that states none takes the default its
    /// connection type declares (<c>MsSqlConnectionType</c>'s DeclaredDefaults), which a host changes with <c>ServiceTypeDefaults.Override</c> before
    /// Register; a create that leaves it out stores nothing (<see cref="ResolvedAtUseAttribute"/>).
    /// </remarks>
    [ResolvedAtUse]
    public bool? BulkCopyTableLock { get; set; }

    /// <summary>
    /// Gets or sets the default schema to use for operations.
    /// </summary>
    /// <remarks>
    /// FDW chooses no value for it: the connection states it, and the validator refuses an empty one (FDW-3580).
    /// </remarks>
    public string DefaultSchema { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether to trust the server certificate.
    /// </summary>
    [CallerChoice]
    public bool TrustServerCertificate { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to encrypt the connection.
    /// </summary>
    public bool Encrypt { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to enable connection pooling.
    /// </summary>
    public bool EnableConnectionPooling { get; set; }

    /// <summary>
    /// Gets or sets the minimum pool size.
    /// </summary>
    public int MinPoolSize { get; set; }

    /// <summary>
    /// Gets or sets the maximum pool size.
    /// </summary>
    public int MaxPoolSize { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to enable multiple active result sets (MARS).
    /// </summary>
    public bool EnableMultipleActiveResultSets { get; set; }

    /// <summary>
    /// Gets or sets the application name to use in the connection.
    /// </summary>
    public string? ApplicationName { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to automatically discover and persist schema on connection.
    /// </summary>
    public bool AutoDiscoverSchema { get; set; }

    /// <summary>
    /// Gets or sets the named default-value policy this connection resolves through
    /// <c>DefaultValues.ByName("MsSql").ByName(...)</c>.
    /// </summary>
    /// <remarks>
    /// Null means "use the framework-shipped <c>\"Default\"</c> policy" — an explicit, approved
    /// fallback resolved at the call site (<c>DefaultValuePolicy ?? "Default"</c>), never baked in
    /// here. An organization names its own policy (shipped from its own assembly against
    /// <c>MsSqlDefaults</c>) to override how this connection decides, per field, whether to omit a
    /// column on write or send an explicit value.
    /// </remarks>
    public string? DefaultValuePolicy { get; set; }

    /// <summary>
    /// Gets or sets when schema was last imported for this connection.
    /// </summary>
    public DateTimeOffset? LastSchemaImportDate { get; set; }

    /// <summary>
    /// Gets or sets the active connection limits for this connection.
    /// Multiple limit kinds (RateLimit, QueryTimeout, etc.) can be active simultaneously.
    /// </summary>
    /// <remarks>
    /// [NotMapped] — loaded from conn.MsSqlConnectionLimit header+subtype tables by the cascade loader.
    /// </remarks>
    [NotMapped]
    public IList<MsSqlConnectionLimitConfiguration> Limits { get; set; } = new List<MsSqlConnectionLimitConfiguration>();

    #endregion
}

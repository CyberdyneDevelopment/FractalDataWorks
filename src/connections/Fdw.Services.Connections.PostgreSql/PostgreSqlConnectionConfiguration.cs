using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Conventions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.PostgreSql.Authentication;

namespace Fdw.Services.Connections.PostgreSql;

/// <summary>
/// Configuration for PostgreSQL connections.
/// Standalone typed body POCO — no longer inherits from <c>IConnectionImplementationConfiguration</c>.
/// Persisted to <c>conn.PostgreSqlConnection</c> as a child of <c>conn.Connection</c> via <c>ConnectionRowId</c>.
/// </summary>
/// <remarks>
/// <para>
/// Configuration patterns: <b>Pattern A</b> (typed columns: Host, Database, Port, SslMode, etc.) +
/// <b>Pattern B</b> (typed-body specialization: conn.PostgreSqlConnection.ConnectionId FK to conn.Connection.Id) +
/// <b>Pattern C</b> (PropertyCollection: <c>AdditionalProperties</c> dict bound via DataContainerKey seed row
/// <c>TypeId='PropertyCollection', Name='Authentication'</c> → child container conn.PostgreSqlConnectionAuthentication).
/// </para>
/// <para>
/// The endpoint creates a <c>IConnectionImplementationConfiguration</c>
/// first (writing conn.Connection), then creates this record with <c>ConnectionRowId</c> pointing to
/// the parent's <c>RowId</c>.
/// </para>
/// </remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Connection", ServiceType = "PostgreSql")]
public partial class PostgreSqlConnectionConfiguration : IDatabaseConnectionConfiguration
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
    // IGenericConfiguration — typed body identity
    // ========================================

    /// <summary>
    /// Gets or sets the unique identifier for this typed body row (conn.PostgreSqlConnection.Id).
    /// Minted by the implementation provider
    /// via <see cref="Guid.CreateVersion7()"/> when <see cref="Guid.Empty"/>.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name this configuration is resolved by.</summary>

    /// <summary>Gets or sets the name this configuration is resolved by.</summary>
    // Why it maps with no column of its own: the name is the domain's, and there is one
    // name for a configured member. The domain provider joins the domain row to this one,
    // and the join's result set is what carries it in.
    public string Name { get; set; } = string.Empty;


    #region PostgreSQL Specific Properties

    /// <summary>
    /// Gets or sets the PostgreSQL server hostname or IP address.
    /// </summary>
    /// <remarks>
    /// FDW chooses no value for it: the connection states it, and the validator refuses an empty one (FDW-3580).
    /// </remarks>
    public string Host { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the database name.
    /// </summary>
    public string Database { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the PostgreSQL port.
    /// </summary>
    public int Port { get; set; }

    /// <summary>
    /// Gets or sets the SSL mode for the connection.
    /// </summary>
    /// <remarks>
    /// Supported values: Disable, Allow, Prefer, Require, VerifyCA, VerifyFull.
    /// </remarks>
    public string SslMode { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the command timeout in seconds, or <see langword="null"/> when the connection states none (FDW-3284).
    /// </summary>
    /// <remarks>
    /// No number is assumed here or in the column. A connection that states none takes the default its connection type declares
    /// (<c>PostgreSqlConnectionType</c>'s DeclaredDefaults), which a host changes with <c>ServiceTypeDefaults.Override</c> before Register (FDW-4904). A create that leaves it out stores
    /// nothing (<see cref="ResolvedAtUseAttribute"/>), so the default is resolved each time the connection is built.
    /// </remarks>
    [ResolvedAtUse]
    public int? CommandTimeout { get; set; }

    /// <inheritdoc/>
    public int MaxSerialInsert { get; set; }

    /// <inheritdoc/>
    public int? MaxParametersBeforeTempTable { get; set; }

    /// <summary>
    /// Gets or sets the connection timeout in seconds, or <see langword="null"/> when the connection states none (FDW-3580).
    /// </summary>
    /// <remarks>
    /// No number is assumed here or in the column. A connection that states none takes the default its connection type declares
    /// (<c>PostgreSqlConnectionType</c>'s DeclaredDefaults), which a host changes with <c>ServiceTypeDefaults.Override</c> before Register (FDW-4904). A create that leaves it out stores
    /// nothing (<see cref="ResolvedAtUseAttribute"/>), so the default is resolved each time the connection is built.
    /// </remarks>
    [ResolvedAtUse]
    public int? ConnectionTimeout { get; set; }

    /// <summary>
    /// Gets or sets the default schema to use for operations.
    /// </summary>
    /// <remarks>
    /// FDW chooses no value for it: the connection states it, and the validator refuses an empty one (FDW-3580).
    /// </remarks>
    public string DefaultSchema { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the maximum pool size.
    /// </summary>
    public int MaxPoolSize { get; set; }

    /// <summary>
    /// Gets or sets the minimum pool size.
    /// </summary>
    public int MinPoolSize { get; set; }

    /// <summary>
    /// Gets or sets the application name to report to PostgreSQL.
    /// </summary>
    public string? ApplicationName { get; set; }

    /// <summary>
    /// Gets or sets the authentication method discriminator (a <see cref="PostgreSqlAuthenticationTypes"/>
    /// option: None/Password). The factory resolves the typed method via
    /// <c>PostgreSqlAuthenticationTypes.ByName(AuthenticationType)</c> and delegates secret resolution to it.
    /// </summary>
    /// <remarks>
    /// Why: empty string, never null, is the "not yet supplied" marker — "None" is a real,
    /// selectable auth option, not a silently-assumed default. PostgreSqlConnectionFactory already
    /// fails loud via <c>string.IsNullOrEmpty(authTypeName)</c> when this is empty.
    /// </remarks>
    [ValuesFrom(typeof(PostgreSqlAuthenticationTypes))]
    public string AuthenticationType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the authentication key-value configuration for the selected method (SecretManagerName
    /// plus the method's own secret-name keys). Each <see cref="PostgreSqlAuthenticationTypes"/> option
    /// parses its own keys.
    /// </summary>
    /// <remarks>
    /// Populated by the gateway cascade from conn.PostgreSqlConnectionAuthentication.
    /// [NotMapped] because the values live in the child KVP table, not a column on this row.
    /// </remarks>
    [NotMapped]
    [ConfigurationChildTable("PostgreSqlConnectionProperty")]
    public IDictionary<string, string?> AdditionalProperties { get; set; } = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the named default-value policy this connection resolves through
    /// <c>DefaultValues.ByName("PostgreSql").ByName(...)</c>.
    /// </summary>
    /// <remarks>
    /// No <c>PostgreSqlDefaults</c> child collection exists yet — this is the configuration slot,
    /// ready for whenever one is registered. Null means "use the framework-shipped
    /// <c>\"Default\"</c> policy" — an explicit, approved fallback resolved at the call site
    /// (<c>DefaultValuePolicy ?? "Default"</c>), never baked in here.
    /// </remarks>
    public string? DefaultValuePolicy { get; set; }

    #endregion
}

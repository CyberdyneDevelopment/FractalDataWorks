using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Conventions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Sqlite.Authentication;

namespace Fdw.Services.Connections.Sqlite;

/// <summary>
/// Configuration for SQLite connections.
/// Persisted to <c>conn.SqliteConnectionConfiguration</c> as a child of <c>conn.Connection</c> via <c>ConnectionRowId</c>.
/// </summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Connection", ServiceType = "Sqlite")]
public partial class SqliteConnectionConfiguration : IConnectionImplementationConfiguration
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
    /// Gets or sets the unique identifier for this typed body row (conn.SqliteConnection.Id).
    /// Minted by the provider via <see cref="Guid.CreateVersion7()"/> when <see cref="Guid.Empty"/>.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name this configuration is resolved by.</summary>

    /// <summary>Gets or sets the name this configuration is resolved by.</summary>
    // Why it maps with no column of its own: the name is the domain's, and there is one
    // name for a configured member. The domain provider joins the domain row to this one,
    // and the join's result set is what carries it in.
    public string Name { get; set; } = string.Empty;

    // ========================================
    // SQLite-specific properties
    // ========================================

    /// <summary>
    /// Gets or sets the SQLite data source (file path or :memory:).
    /// </summary>
    public string DataSource { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the SQLite open mode.
    /// Valid values: ReadWriteCreate, ReadWrite, ReadOnly, Memory.
    /// </summary>
    public string Mode { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the SQLite cache mode.
    /// Valid values: Default, Shared, Private.
    /// </summary>
    public string Cache { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether to enforce SQLite foreign key constraints.
    /// </summary>
    public bool ForeignKeys { get; set; }

    /// <summary>
    /// Gets or sets the default command timeout in seconds, or <see langword="null"/> when the connection states none (FDW-3284).
    /// </summary>
    /// <remarks>
    /// No number is assumed here or in the column. A connection that states none takes the default its connection type declares
    /// (<c>SqliteConnectionType</c>'s DeclaredDefaults), which a host changes with <c>ServiceTypeDefaults.Override</c> before Register (FDW-4904). A create that leaves it out stores
    /// nothing (<see cref="ResolvedAtUseAttribute"/>), so the default is resolved each time the connection is built.
    /// </remarks>
    [ResolvedAtUse]
    public int? DefaultTimeout { get; set; }

    // ========================================
    // Authentication (like every other connection: a selector + a KVP the auth method parses)
    // ========================================

    /// <summary>
    /// Gets or sets the authentication method name (a <see cref="SqliteAuthenticationTypes"/> option:
    /// "None" or "EncryptionKey"). The factory resolves the typed method via
    /// <c>SqliteAuthenticationTypes.ByName(AuthenticationType)</c> and delegates secret resolution to it.
    /// </summary>
    /// <remarks>
    /// FDW chooses no method for it: the connection states one ("None" included), and the validator refuses an empty one,
    /// as the host-identity check already did (FDW-3580).
    /// </remarks>
    [ValuesFrom(typeof(SqliteAuthenticationTypes))]
    public string AuthenticationType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the authentication KVP for the selected method (e.g. SecretManagerName/SecretKeyName
    /// for EncryptionKey). Each <see cref="SqliteAuthenticationTypes"/> option declares and parses its
    /// own keys.
    /// </summary>
    /// <remarks>
    /// [NotMapped] because the values live in the child KVP table <c>conn.SqliteConnectionAuthentication</c>,
    /// not columns on this row — mirroring MsSql's <c>conn.MsSqlConnectionAuthentication</c>. SQLite is a
    /// connection like any other; it is not a special-cased pair of columns.
    /// </remarks>
    [NotMapped]
    [ConfigurationChildTable("SqliteConnectionProperty")]
    public IDictionary<string, string?> AdditionalProperties { get; set; } = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the named default-value policy this connection resolves through
    /// <c>DefaultValues.ByName("Sqlite").ByName(...)</c>.
    /// </summary>
    /// <remarks>
    /// No <c>SqliteDefaults</c> child collection exists yet — this is the configuration slot,
    /// ready for whenever one is registered. Null means "use the framework-shipped
    /// <c>\"Default\"</c> policy" — an explicit, approved fallback resolved at the call site
    /// (<c>DefaultValuePolicy ?? "Default"</c>), never baked in here.
    /// </remarks>
    public string? DefaultValuePolicy { get; set; }
}

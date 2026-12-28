using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using CmdBuilders = Fdw.Commands.Data.Extensions;


namespace Fdw.Services.Configuration;

/// <summary>
/// Abstract base for configuration command TypeCollection options. Concrete subclasses declare
/// their <see cref="TableName"/> and inherit the default verbs that build standard
/// Query/Insert/Update/Delete commands against <c>{dataStoreName}.{pathName}.{TableName}</c>
/// with <c>IsCurrent=1 AND IsDeleted=0</c> filters and optional cascade.
/// </summary>
/// <typeparam name="TConfig">The concrete configuration type this command targets.</typeparam>
/// <remarks>
/// The <c>dataStoreName</c> and <c>pathName</c> are passed into each verb at call time (by the
/// provider) rather than stored on the instance, so a single Commands TypeOption instance can
/// serve multiple DataStores (primary + read-replica, ConfigurationDb vs AuthDb, etc).
/// </remarks>
public abstract class ConfigurationCommandBase<TConfig> : IConfigurationCommands
    where TConfig : class, IGenericConfiguration
{
    /// <summary>Gets the table name this command targets.</summary>
    public string TableName { get; }

    /// <inheritdoc />
    public string ContainerName => TableName;

    /// <inheritdoc />
    public string Name => TableName;

    /// <summary>Gets the command's identity, which is its table name.</summary>
    public object Id => TableName;

    /// <inheritdoc />
    public string Category => "ConfigurationCommand";

    /// <inheritdoc />
    public Type ConfigType => typeof(TConfig);

    /// <inheritdoc />
    IDataCommand IConfigurationCommands.Create(string dataStoreName, string pathName, IGenericConfiguration record)
        => Create(dataStoreName, pathName, (TConfig)record);

    IDataCommand IConfigurationCommands.Create(string dataStoreName, string pathName, IGenericConfiguration record, IReadOnlyDictionary<string, object?> fieldValues)
        => Create(dataStoreName, pathName, (TConfig)record, fieldValues);

    IDataCommand IConfigurationCommands.Insert(string dataStoreName, string pathName, IGenericConfiguration record, IReadOnlyDictionary<string, object?> fieldValues)
        => Insert(dataStoreName, pathName, (TConfig)record, fieldValues);

    /// <summary>
    /// Initializes a new instance of <see cref="ConfigurationCommandBase{TConfig}"/> with the table name.
    /// </summary>
    protected ConfigurationCommandBase(string tableName)
    {
        TableName = tableName;
    }

    /// <summary>
    /// The column that holds this configuration's natural-key name, used by Get(name). Defaults to "Name";
    /// override when the identity column differs (e.g. catalog.DataSetAnnotation keys on "DataSetName").
    /// </summary>
    protected virtual string NameColumn => "Name";

    /// <summary>The column that holds this configuration's natural-key name, for a reader that selects rows by name without this command's own read (FDW-9322).</summary>
    public string NameColumnName => NameColumn;

    /// <summary>The column that holds this configuration's durable id, for the same reader (FDW-9322).</summary>
    public string IdColumnName => IdColumn;

    /// <summary>
    /// The column that holds this configuration's durable id.
    /// </summary>
    protected virtual string IdColumn => "Id";

    /// <summary>Creates a version-on-write save of a record whose fields are all mapped properties.</summary>
    /// <param name="dataStoreName">The data store name.</param>
    /// <param name="pathName">The path (schema) name.</param>
    /// <param name="record">The record to save.</param>
    /// <returns>The save command.</returns>
    public virtual IDataCommand Create(string dataStoreName, string pathName, TConfig record)
        => new ConfigurationSaveCommand<TConfig>(record, replacesCurrent: true);

    /// <summary>
    /// Creates a version-on-write save of a record plus field values its properties do not carry --
    /// the Foreign key fields its owner fills with the owner's key values.
    /// </summary>
    /// <param name="dataStoreName">The data store name.</param>
    /// <param name="pathName">The path (schema) name.</param>
    /// <param name="record">The record to save.</param>
    /// <param name="fieldValues">The field values written with the record, keyed by field name.</param>
    /// <returns>The save command.</returns>
    public virtual IDataCommand Create(string dataStoreName, string pathName, TConfig record, IReadOnlyDictionary<string, object?> fieldValues)
        => new ConfigurationSaveCommand<TConfig>(record, fieldValues, replacesCurrent: true);

    /// <summary>
    /// Creates an insert-only write of a record plus field values its properties do not carry: the row is
    /// written and nothing is retired.
    /// </summary>
    /// <param name="dataStoreName">The data store name.</param>
    /// <param name="pathName">The path (schema) name.</param>
    /// <param name="record">The record to insert.</param>
    /// <param name="fieldValues">The field values written with the record, keyed by field name.</param>
    /// <returns>The insert command.</returns>
    /// <remarks>
    /// For a row that replaces nothing: a child written under its owner's new row, or a new version of a
    /// row whose previous version the caller has just retired with <see cref="Supersede"/>. Unlike
    /// the field values of <c>Create</c>, which also select the row it retires, these are only written.
    /// </remarks>
    public virtual IDataCommand Insert(string dataStoreName, string pathName, TConfig record, IReadOnlyDictionary<string, object?> fieldValues)
        => new ConfigurationSaveCommand<TConfig>(record, fieldValues, replacesCurrent: false);

    /// <summary>
    /// Applies the version predicate: the current version, or the version in force at
    /// <paramref name="asOf"/> when an instant is supplied.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Why one helper rather than a filter per verb: "which version" is a single decision that every
    /// read has to make identically. Spread across six call sites it drifts — one verb starts
    /// answering as-of and another keeps answering current, and a restatement silently mixes
    /// definitions from two different points in time.
    /// </para>
    /// <para>
    /// The as-of branch deliberately drops the <c>IsCurrent</c> filter — that filter is precisely
    /// what pins a read to the present, so keeping it would make every historical query return
    /// either today's row or nothing. <c>IsDeleted</c> stays: a deleted record is not "the version
    /// in force", it is a record that was withdrawn.
    /// </para>
    /// <para>
    /// The interval is half-open — <c>EffectiveStart &lt;= asOf &lt; EffectiveEnd</c>, with a NULL
    /// end meaning still in force. Half-open is what makes consecutive versions tile the timeline
    /// without overlapping: a version ending at midnight and the next starting at midnight yields
    /// exactly one row for that instant, where a closed interval would return both and force the
    /// caller to break the tie.
    /// </para>
    /// </remarks>
    protected static QueryCommandBuilder<TConfig> ApplyVersionFilter(
        QueryCommandBuilder<TConfig> builder,
        DateTimeOffset? asOf)
    {
        if (asOf is null)
        {
            return builder
                .Where("IsCurrent", true)
                .Where("IsDeleted", false);
        }

        return builder
            .Where("EffectiveStart", FilterOperators.ByName("LessThanOrEqual"), asOf.Value)
            .BeginOrGroup()
                .Where("EffectiveEnd", FilterOperators.ByName("GreaterThan"), asOf.Value)
                .Where("EffectiveEnd", FilterOperators.ByName("IsNull"), null)
            .EndGroup()
            .Where("IsDeleted", false);
    }

    /// <summary>
    /// Whether the record's type tells that its table carries a <c>TenantId</c> column, so a read or write by name can be limited to a tenant: a
    /// tenant-owned record (its own <c>TenantId</c>), or an organization-owned one — an organization is within a tenant, so
    /// <c>conn.Connection</c>, <c>pipe.Pipeline</c> and <c>data.DataSet</c> carry the tenant too, though the record surfaces
    /// only the organization (FDW-10867). The query filters the column by name; it does not read it off the record.
    /// </summary>
    private static bool RecordCarriesTenant
        => typeof(ITenantOwnedDomainConfiguration).IsAssignableFrom(typeof(TConfig))
            || typeof(IOrganizationOwnedDomainConfiguration).IsAssignableFrom(typeof(TConfig));

    /// <summary>Whether the table has a <c>TenantId</c> column: the record's type tells it, or the domain's provider declares it (FDW-10906).</summary>
    internal virtual bool TableCarriesTenant => RecordCarriesTenant;

    /// <summary>
    /// The condition that limits a read under a system context carrying <paramref name="systemTenant"/> to the rows of that
    /// tenant and of the shared (global, default) tenants: TenantId is the tenant or is in the shared set, whatever the
    /// visibility group or organization. A system context is no person, so a row narrowed to an organization and a Restricted
    /// row — both read only from a system context (<c>security.fn_TenantFilter</c>, FDW-1086) — are its own tenant's and
    /// stay readable; two matches of one name are refused as before. Null when there is no system tenant or the table carries
    /// no tenant, so the read is not narrowed (FDW-10867). The two forms of the scope — this node and
    /// <see cref="ApplySystemTenantScope"/> on a builder — are the same filter and change together.
    /// </summary>
    protected static IFilterNode? SystemTenantScope(Guid? systemTenant)
        => TenantCondition(systemTenant, RecordCarriesTenant);

    private static IFilterNode? TenantCondition(Guid? systemTenant, bool carriesTenant)
        => systemTenant is { } tenant && carriesTenant
            ? MemberScope.OrPlatform(MemberScope.OfTenant(tenant))
            : null;

    /// <summary>Adds <see cref="SystemTenantScope"/> to a builder, or returns it unchanged when there is no scope (FDW-10867).</summary>
    protected static QueryCommandBuilder<TConfig> ApplySystemTenantScope(QueryCommandBuilder<TConfig> builder, Guid? systemTenant)
        => AddTenantCondition(builder, systemTenant, RecordCarriesTenant);

    /// <summary>Adds the same condition for a table the caller knows to carry a tenant or not (FDW-10906).</summary>
    private protected static QueryCommandBuilder<TConfig> AddTenantCondition(QueryCommandBuilder<TConfig> builder, Guid? systemTenant, bool carriesTenant)
    {
        if (systemTenant is not { } tenant || !carriesTenant)
            return builder;

        return builder
            .BeginOrGroup()
                .Where(nameof(ITenantOwnedDomainConfiguration.TenantId), tenant)
                .Where(nameof(ITenantOwnedDomainConfiguration.TenantId), FilterOperators.ByName("In"), PlatformTenants.Shared.Cast<object?>().ToList())
            .EndGroup();
    }

    /// <summary>Builds a query for a configuration record by name.</summary>
    /// <param name="dataStoreName">The data store to read from.</param>
    /// <param name="pathName">The path within the data store.</param>
    /// <param name="name">The configuration's name.</param>
    /// <param name="asOf">
    /// When supplied, returns the version in force at that instant instead of the current version.
    /// Only meaningful for configurations declared <c>Temporal</c>.
    /// </param>
    /// <param name="systemTenant">
    /// The tenant a system context carries, when the read runs under one, so a tenant-owned table is limited to that
    /// tenant's own and the shared rows (<see cref="SystemTenantScope"/>, FDW-10867). Null leaves the read as it was.
    /// </param>
    public virtual IDataCommand Get(string dataStoreName, string pathName, string name, DateTimeOffset? asOf = null, Guid? systemTenant = null)
    {
        return AddTenantCondition(
                ApplyVersionFilter(
                    new QueryCommandBuilder<TConfig>(dataStoreName, pathName, TableName).Where(NameColumn, name),
                    asOf),
                systemTenant,
                TableCarriesTenant)
            .Build().Command;
    }

    /// <summary>
    /// Builds a Logical-key parented query: WHERE [{ParentLogicalIdColumn}] = @value AND IsCurrent=1 AND IsDeleted=0.
    /// Logical FK columns reference the parent's durable Id (e.g. ConnectionId → Connection.Id).
    /// IsCurrent filter is mandatory because the same logical Id can appear in multiple version rows.
    /// </summary>
    protected internal virtual IDataCommand GetByParent(string dataStoreName, string pathName, string parentIdColumn, Guid parentId, DateTimeOffset? asOf = null)
    {
        return ApplyVersionFilter(
                new QueryCommandBuilder<TConfig>(dataStoreName, pathName, TableName).Where(parentIdColumn, parentId),
                asOf)
            .Build().Command;
    }

    /// <summary>
    /// Builds a Physical-key parented query: WHERE [{ParentPhysicalRowIdColumn}] = @value.
    /// Physical FK columns reference the parent's version-specific RowId (e.g. ConnectionRowId → Connection.RowId).
    /// No IsCurrent filter — RowId is unique per version row, so the predicate is already version-specific.
    /// </summary>
    protected internal virtual IDataCommand GetByPhysicalParent(string dataStoreName, string pathName, string parentRowIdColumn, Guid parentRowId)
    {
        return new QueryCommandBuilder<TConfig>(dataStoreName, pathName, TableName)
            .Where(parentRowIdColumn, parentRowId)
            .Where("IsDeleted", false)
            .Build().Command;
    }

    /// <summary>
    /// Builds a typed-body read by joining the child table to its parent on the foreign key, filtered
    /// by the parent's durable Id. The join column names are supplied explicitly by the caller (the
    /// configuration provider reads them from the container's FK metadata) — this verb never reads
    /// metadata itself.
    /// </summary>
    /// <param name="dataStoreName">DataStore name (e.g. "PlatformConfiguration").</param>
    /// <param name="pathName">Schema/path name (e.g. "sec", "conn").</param>
    /// <param name="childForeignKeyColumn">The child's FK column (e.g. "CredentialServiceRowId").</param>
    /// <param name="parentTable">The parent table to join to (e.g. "CredentialService").</param>
    /// <param name="parentJoinColumn">The parent column the FK references — its physical PK (e.g. "RowId").</param>
    /// <param name="parentKeyColumn">The parent's durable-Id column to filter on (e.g. "Id").</param>
    /// <param name="parentKeyValue">The parent's durable Id value.</param>
    /// <param name="asOf">
    /// When supplied, returns the child versions in force at that instant instead of the current
    /// ones. Only meaningful for configurations declared <c>Temporal</c>.
    /// </param>
    protected internal virtual IDataCommand GetByParentJoin(
        string dataStoreName,
        string pathName,
        string childForeignKeyColumn,
        string parentTable,
        string parentJoinColumn,
        string parentKeyColumn,
        Guid parentKeyValue,
        DateTimeOffset? asOf = null)
    {
        var builder = ApplyVersionFilter(
                new QueryCommandBuilder<TConfig>(dataStoreName, pathName, TableName)
                    .Join(parentTable, childForeignKeyColumn, parentJoinColumn),
                asOf)
            .Where(string.Concat(parentTable, ".", parentKeyColumn), parentKeyValue);

        if (asOf is null)
            builder = builder
                .Where(string.Concat(parentTable, ".IsCurrent"), true)
                .Where(string.Concat(parentTable, ".IsDeleted"), false);

        return builder.Build().Command;
    }

    /// <summary>Builds a query for a configuration record by id.</summary>
    /// <param name="dataStoreName">The data store to read from.</param>
    /// <param name="pathName">The path within the data store.</param>
    /// <param name="id">The configuration's durable logical Id.</param>
    /// <param name="asOf">
    /// When supplied, returns the version in force at that instant instead of the current version.
    /// Only meaningful for configurations declared <c>Temporal</c>.
    /// </param>
    public virtual IDataCommand Get(string dataStoreName, string pathName, Guid id, DateTimeOffset? asOf = null)
    {
        return ApplyVersionFilter(
                new QueryCommandBuilder<TConfig>(dataStoreName, pathName, TableName).Where(IdColumn, id),
                asOf)
            .Build().Command;
    }

    /// <summary>Builds a query for the deleted configuration records: the version each had when it was deleted (FDW-9987).</summary>
    /// <param name="dataStoreName">The data store to read from.</param>
    /// <param name="pathName">The path within the data store.</param>
    /// <remarks>A delete marks a record's row and leaves it current, so a deleted record is read from the one row that is current and deleted.</remarks>
    public virtual IDataCommand ListDeleted(string dataStoreName, string pathName)
        => OnlyDeleted(new QueryCommandBuilder<TConfig>(dataStoreName, pathName, TableName)).OrderBy(NameColumn).Build().Command;

    /// <summary>Builds a query for one deleted configuration record by its durable id (FDW-9987).</summary>
    /// <param name="dataStoreName">The data store to read from.</param>
    /// <param name="pathName">The path within the data store.</param>
    /// <param name="id">The configuration's durable id.</param>
    public virtual IDataCommand GetDeleted(string dataStoreName, string pathName, Guid id)
        => OnlyDeleted(new QueryCommandBuilder<TConfig>(dataStoreName, pathName, TableName).Where(IdColumn, id)).Build().Command;

    /// <summary>Builds the deleted-record counterpart of <see cref="GetByParentJoin"/>: the row deleted together with its deleted parent (FDW-9987).</summary>
    /// <param name="dataStoreName">The data store to read from.</param>
    /// <param name="pathName">The path within the data store.</param>
    /// <param name="childForeignKeyColumn">The child's Foreign key column.</param>
    /// <param name="parentTable">The parent table to join to.</param>
    /// <param name="parentJoinColumn">The parent column the Foreign key references.</param>
    /// <param name="parentKeyColumn">The parent's durable-Id column to filter on.</param>
    /// <param name="parentKeyValue">The parent's durable Id value.</param>
    protected internal virtual IDataCommand GetDeletedByParentJoin(
        string dataStoreName,
        string pathName,
        string childForeignKeyColumn,
        string parentTable,
        string parentJoinColumn,
        string parentKeyColumn,
        Guid parentKeyValue)
        => OnlyDeleted(new QueryCommandBuilder<TConfig>(dataStoreName, pathName, TableName)
                .Join(parentTable, childForeignKeyColumn, parentJoinColumn))
            .Where(string.Concat(parentTable, ".", parentKeyColumn), parentKeyValue)
            .Where(string.Concat(parentTable, ".IsCurrent"), true)
            .Where(string.Concat(parentTable, ".IsDeleted"), true)
            .Build().Command;

    private static QueryCommandBuilder<TConfig> OnlyDeleted(QueryCommandBuilder<TConfig> builder)
        => builder.Where("IsCurrent", true).Where("IsDeleted", true);

    /// <summary>Builds a query for every version of a configuration record by its durable id: current, retired and deleted alike.</summary>
    /// <param name="dataStoreName">The data store to read from.</param>
    /// <param name="pathName">The path within the data store.</param>
    /// <param name="id">The configuration's durable id.</param>
    /// <remarks>Used only to tell a member that was retired from one that was never there (FDW-6221); every read of a member's content filters on the version.</remarks>
    public virtual IDataCommand ListVersions(string dataStoreName, string pathName, Guid id)
        => new QueryCommandBuilder<TConfig>(dataStoreName, pathName, TableName).Where(IdColumn, id).Build().Command;

    /// <summary>Builds a query for all current, non-deleted configuration records.</summary>
    /// <param name="dataStoreName">The data store to read from.</param>
    /// <param name="pathName">The path within the data store.</param>
    /// <param name="asOf">
    /// When supplied, returns the versions in force at that instant instead of the current ones.
    /// Only meaningful for configurations declared <c>Temporal</c>.
    /// </param>
    public virtual IDataCommand List(string dataStoreName, string pathName, DateTimeOffset? asOf = null)
    {
        return ApplyVersionFilter(
                new QueryCommandBuilder<TConfig>(dataStoreName, pathName, TableName),
                asOf)
            .Build().Command;
    }

    /// <summary>Builds a query for one page of the current, non-deleted configuration records, in name order.</summary>
    /// <param name="dataStoreName">The data store to read from.</param>
    /// <param name="pathName">The path within the data store.</param>
    /// <param name="skip">How many records precede the page.</param>
    /// <param name="take">How many records the page holds at most.</param>
    /// <remarks>
    /// Ordered by name because a page is only a page of something in a fixed order: without one, two
    /// requests for consecutive pages may overlap or skip rows. Name is unique among current records,
    /// so the order is total.
    /// </remarks>
    public virtual IDataCommand List(string dataStoreName, string pathName, int skip, int take)
    {
        return ApplyVersionFilter(
                new QueryCommandBuilder<TConfig>(dataStoreName, pathName, TableName),
                null)
            .OrderBy(NameColumn)
            .Paging(skip, take)
            .Build().Command;
    }

    /// <summary>The name of the column a count query returns its number in.</summary>
    public const string CountColumn = "Total";

    /// <summary>Builds a query for one page of the current, non-deleted records a <see cref="DomainQuery"/> selects.</summary>
    /// <param name="dataStoreName">The data store to read from.</param>
    /// <param name="pathName">The path within the data store.</param>
    /// <param name="query">The caller's filter, ordering and page.</param>
    /// <param name="keyFields">
    /// The container's declared key fields, read from its configuration by the provider. They complete
    /// the ordering, so two requests for consecutive pages cannot overlap or skip a row.
    /// </param>
    /// <param name="systemTenant">
    /// The tenant a system context carries, when the read runs under one, so a tenant-owned table is limited to that
    /// tenant's own and the shared rows (<see cref="SystemTenantScope"/>, FDW-10867). Null leaves the read as it was.
    /// </param>
    /// <remarks>
    /// The version predicates are always present and the caller's filter is ANDed to them: a query can
    /// narrow what is current, never reach a retired or deleted row. With no ordering asked for, the
    /// records come in name order, as <c>List</c> returns them. The page asks for one row past the
    /// take: that row is how the page knows another follows, without counting.
    /// </remarks>
    public virtual IDataCommand Get(string dataStoreName, string pathName, DomainQuery query, IReadOnlyList<string> keyFields, Guid? systemTenant = null)
    {
        return new QueryCommand<TConfig>
        {
            Filter = QueryFilter(query, systemTenant),
            Ordering = QueryOrdering(query, keyFields),
            Paging = new PagingExpression { Skip = query.Skip, Take = query.Take + 1 },
        };
    }

    /// <summary>Builds a query that counts the current, non-deleted records a <see cref="DomainQuery"/> selects.</summary>
    /// <param name="dataStoreName">The data store to read from.</param>
    /// <param name="pathName">The path within the data store.</param>
    /// <param name="query">The caller's filter; its ordering and page do not apply to a count.</param>
    /// <param name="systemTenant">
    /// The tenant a system context carries, when the count runs under one, so a tenant-owned table is limited to that
    /// tenant's own and the shared rows (<see cref="SystemTenantScope"/>, FDW-10867), to match the page it counts for. Null
    /// leaves the count as it was.
    /// </param>
    /// <returns>A query whose one row carries the number in <see cref="CountColumn"/>.</returns>
    public virtual IDataCommand Count(string dataStoreName, string pathName, DomainQuery query, Guid? systemTenant = null)
    {
        return new QueryCommand<Dictionary<string, object?>>
        {
            Filter = QueryFilter(query, systemTenant),
            Aggregation = new AggregationExpression
            {
                GroupByFields = [],
                Aggregations = new Dictionary<string, string>(StringComparer.Ordinal) { [CountColumn] = "COUNT(*)" },
            },
        };
    }

    /// <summary>The rows a domain read selects, read with a join too: each row comes back as its columns, the join's among them (FDW-8143).</summary>
    /// <param name="rows">A query this class built that selects domain rows.</param>
    /// <param name="join">The join to add.</param>
    /// <returns>The query, answering each row by column name.</returns>
    public IDataCommand Joined(IDataCommand rows, IJoinExpression join)
    {
        var query = (IQueryCommand)rows;
        return new QueryCommand<Dictionary<string, object?>>
        {
            Metadata = query.Metadata,
            Filter = query.Filter,
            Projection = query.Projection,
            Ordering = query.Ordering,
            Paging = query.Paging,
            Joins = [.. query.Joins, join],
        };
    }

    /// <summary>Creates a retire, not a delete, of the current row whose durable id is <paramref name="id"/>.</summary>
    /// <param name="dataStoreName">The data store name.</param>
    /// <param name="pathName">The path (schema) name.</param>
    /// <param name="id">The durable id of the row whose current version is retired.</param>
    /// <remarks>
    /// For replacing a row with a new version of itself when the new version is written by
    /// <c>Insert</c>. The row stops being current and is not marked deleted, so it stays in the row's
    /// history as what the row used to be. <c>Delete</c> is the retire that also marks it deleted.
    /// </remarks>
    public virtual IDataCommand Supersede(string dataStoreName, string pathName, Guid id)
        => new ConfigurationRetireCommand((KeyTypeBase)KeyTypes.ByName("Logical"), [id], markDeleted: false);

    /// <summary>Builds the claim of a configuration record's current row by its durable id (FDW-9487).</summary>
    /// <param name="id">The configuration's durable id.</param>
    /// <remarks>
    /// The same row <see cref="Get(string, string, Guid, DateTimeOffset?)"/> reads, read with <see cref="IQueryCommand.ClaimsRows"/>: the row is
    /// read under an update lock that the unit of work it runs in holds until it ends, found by an index seek. A write of an existing member
    /// claims the member's row before it writes any of the member's rows, so a second write of the same member waits at its own claim until
    /// the first unit ends, and then reads what that unit committed. It is read inside a unit of work only: a gateway refuses a claim sent to it
    /// on its own (DATAABSTRACTIONS-62042), since there the lock would end with the statement.
    /// </remarks>
    public virtual IDataCommand Claim(Guid id)
        => new QueryCommand<TConfig>
        {
            Filter = new FilterExpression
            {
                Root = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes =
                    [
                        new FilterCondition { PropertyName = IdColumn, Operator = FilterOperators.ByName("Equal"), Value = id },
                        new FilterCondition { PropertyName = "IsCurrent", Operator = FilterOperators.ByName("Equal"), Value = true },
                        new FilterCondition { PropertyName = "IsDeleted", Operator = FilterOperators.ByName("Equal"), Value = false },
                    ],
                },
            },
            ClaimsRows = true,
        };

    // The caller's filter narrows the current rows; it never widens them. A system context's tenant narrows them again (FDW-10867).
    private FilterExpression QueryFilter(DomainQuery query, Guid? systemTenant = null)
    {
        var nodes = new List<IFilterNode>
        {
            new FilterCondition { PropertyName = "IsCurrent", Operator = FilterOperators.ByName("Equal"), Value = true },
            new FilterCondition { PropertyName = "IsDeleted", Operator = FilterOperators.ByName("Equal"), Value = false },
        };
        if (query.Filter?.Root is { } asked)
            nodes.Add(asked);
        if (TenantCondition(systemTenant, TableCarriesTenant) is { } scope)
            nodes.Add(scope);

        return new FilterExpression { Root = new FilterGroup { Operator = LogicalOperator.And, Nodes = nodes } };
    }

    // The order the caller asked for, or name order; then every key field not already ordered on.
    private OrderingExpression QueryOrdering(DomainQuery query, IReadOnlyList<string> keyFields)
    {
        var ascending = SortDirections.ByName("Ascending");
        var ordered = new List<IOrderedField>();
        if (query.Ordering is { OrderedFields.Count: > 0 } asked)
            ordered.AddRange(asked.OrderedFields);
        else
            ordered.Add(new OrderedField { PropertyName = NameColumn, Direction = ascending });

        foreach (var key in keyFields)
        {
            var alreadyOrdered = false;
            foreach (var field in ordered)
            {
                if (string.Equals(field.PropertyName, key, StringComparison.Ordinal))
                {
                    alreadyOrdered = true;
                    break;
                }
            }

            if (!alreadyOrdered)
                ordered.Add(new OrderedField { PropertyName = key, Direction = ascending });
        }

        return new OrderingExpression { OrderedFields = ordered };
    }


    /// <summary>Creates a delete of the record whose durable id is <paramref name="id"/>.</summary>
    /// <remarks>
    /// The id is the value of the key the container declares as Logical; the translator reads which
    /// fields that key names from the container's configuration.
    /// </remarks>
    public virtual IDataCommand Delete(string dataStoreName, string pathName, Guid id)
        => new ConfigurationRetireCommand((KeyTypeBase)KeyTypes.ByName("Logical"), [id], markDeleted: true);

    /// <summary>Creates a retire of every current row whose fields hold <paramref name="fieldValues"/>.</summary>
    public virtual IDataCommand Retire(string dataStoreName, string pathName, IReadOnlyDictionary<string, object?> fieldValues, bool markDeleted)
        => new ConfigurationRetireCommand(fieldValues, markDeleted);

    /// <summary>
    /// Creates a retire of the current row whose fields hold <paramref name="fieldValues"/>, and only while it is still
    /// <paramref name="expectedVersion"/> (FDW-8366). When it is not, the retire fails.
    /// </summary>
    /// <param name="dataStoreName">The data store name.</param>
    /// <param name="pathName">The path (schema) name.</param>
    /// <param name="fieldValues">The fields to match and their values.</param>
    /// <param name="expectedVersion">What identifies the version that was read.</param>
    /// <returns>The retire command.</returns>
    public virtual IDataCommand RetireVersion(
        string dataStoreName, string pathName, IReadOnlyDictionary<string, object?> fieldValues, IReadOnlyDictionary<string, object?> expectedVersion)
        => new ConfigurationRetireCommand(fieldValues, markDeleted: false) { ExpectedVersion = expectedVersion };

    /// <summary>Builds a query returning all versions of a configuration record in descending order.</summary>
    public virtual IDataCommand ViewHistory(string dataStoreName, string pathName, Guid id)
        => new QueryCommandBuilder<TConfig>(dataStoreName, pathName, TableName)
            .Where(IdColumn, id)
            .OrderByDescending("ModifyDate")
            .Build()
            .Command;

    /// <summary>Builds a query that checks whether a current record with the given Id exists.</summary>
    public virtual IDataCommand Validate(string dataStoreName, string pathName, TConfig record)
        => new QueryCommandBuilder<TConfig>(dataStoreName, pathName, TableName)
            .Where(IdColumn, record.Id)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .Build()
            .Command;

    /// <summary>
    /// Returns the cache invalidation tag for this command's table within the given schema path.
    /// Format: "{pathName}.{TableName}" — matches <c>CachePolicy.GetKeyPrefix</c> default convention.
    /// </summary>
    public string CacheTag(string pathName) => string.Concat(pathName, ".", TableName);
}

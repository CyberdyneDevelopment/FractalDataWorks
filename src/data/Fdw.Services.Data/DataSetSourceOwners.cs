using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// Judges whether a data set may read the sources it names, by whose the data set is and whose they are. Both data gateways ask it before a data set runs.
/// </summary>
/// <remarks>
/// <para>
/// A data store, a connection and a data set of the platform are shared with every tenant, so a tenant's data set can name one and its save and its run
/// both find it. Whoever then reads the data set gets rows of the platform's store. So a data set of a tenant runs only over data stores and connections
/// of that tenant, and over data sets of that tenant or of the platform; a data set of the platform runs over what it names, for everyone who may read it.
/// </para>
/// <para>
/// Who asks makes no difference: a person, a schedule, a pipeline and the system context are answered alike. An owner that cannot be read refuses the run.
/// </para>
/// <para>
/// A grant of a connection (<c>IConnectionGrants</c>) opens nothing here. It is given for a purpose, document files or document records, and may be narrowed to a
/// folder; the document stores keep to both. A data set reads the whole connection and knows neither, so a grant of one folder would show the files and
/// records of every tenant the connection is granted to.
/// </para>
/// </remarks>
public sealed class DataSetSourceOwners
{
    private const string DataSetKind = "data set";
    private const string DataStoreKind = "data store";
    private const string ConnectionKind = "connection";
    private const string PlatformOwner = "the platform";

    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly IDomainConfigurationProvider<IDataStoreImplementationConfiguration> _dataStores;
    private readonly IDataStoreProvider? _declared;
    private readonly IConnectionConfigurationProvider? _connections;
    private readonly IConnectionTenants? _connectionTenants;
    private readonly ILogger<DataSetSourceOwners> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataSetSourceOwners"/> class.</summary>
    /// <param name="dataSets">The data sets.</param>
    /// <param name="dataStores">The stored data stores.</param>
    /// <param name="declared">Says whether a data store is one the host declared, which is the platform's.</param>
    /// <param name="connections">The connections, for a source that names one and no data store.</param>
    /// <param name="connectionTenants">Whose each connection is; without it no tenant's data set over a data store runs.</param>
    /// <param name="logger">The logger.</param>
    public DataSetSourceOwners(
        IDataSetConfigurationProvider dataSets,
        IDomainConfigurationProvider<IDataStoreImplementationConfiguration> dataStores,
        IDataStoreProvider? declared,
        IConnectionConfigurationProvider? connections,
        IConnectionTenants? connectionTenants,
        ILogger<DataSetSourceOwners> logger)
    {
        _dataSets = dataSets;
        _dataStores = dataStores;
        _declared = declared;
        _connections = connections;
        _connectionTenants = connectionTenants;
        _logger = logger;
    }

    /// <summary>Says whether a data set may read every source it names, as it was read for this run.</summary>
    /// <param name="dataSet">The data set.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Success, or the first refusal: a source of another owner (<c>DataSetSourceNotOwn</c>), or an owner that could not be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Admit(IDataSetImplementationConfiguration dataSet, CancellationToken cancellationToken)
    {
        var owner = await OwnerOf(_dataSets, dataSet.Id, cancellationToken).ConfigureAwait(false);
        if (!owner.HasSucceeded(out var tenant))
        {
            return NotRead(dataSet, DataSetKind, dataSet.Name, owner);
        }

        if (PlatformTenants.Owns(tenant))
        {
            return Result.Succeeded();
        }

        foreach (var source in dataSet.Sources)
        {
            var admitted = await Source(dataSet, tenant, source, cancellationToken).ConfigureAwait(false);
            if (!admitted.IsSuccess)
            {
                return admitted;
            }
        }

        return dataSet is IGraphDataSetConfiguration graph
            ? await Graph(graph, tenant, cancellationToken).ConfigureAwait(false)
            : Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Source(
        IDataSetImplementationConfiguration dataSet, Guid tenant, DataSetSourceConfiguration source, CancellationToken cancellationToken)
    {
        var reached = Result.Succeeded();
        if (!string.IsNullOrWhiteSpace(source.DataStoreName))
        {
            reached = await DataStore(dataSet, tenant, source.DataStoreName, cancellationToken).ConfigureAwait(false);
        }
        else if (!string.IsNullOrWhiteSpace(source.ConnectionName))
        {
            reached = await Connection(dataSet, tenant, source.ConnectionName, cancellationToken).ConfigureAwait(false);
        }

        return !reached.IsSuccess || (source.SourceDataSetId is null && string.IsNullOrWhiteSpace(source.SourceDataSetName))
            ? reached
            : await DataSet(dataSet, tenant, source.SourceDataSetId, source.SourceDataSetName, cancellationToken).ConfigureAwait(false);
    }

    // A Graph data set has no source list: it reads what its components and their stages name (GraphDataSetReads). The graph judged is the one the run gets.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Graph(IGraphDataSetConfiguration graph, Guid tenant, CancellationToken cancellationToken)
    {
        foreach (var read in GraphDataSetReads.Of(graph).Where(read => !read.IsIntended))
        {
            var admitted = string.Equals(read.Kind, GraphDataSetReadKinds.DataSet, StringComparison.Ordinal)
                ? await DataSet(graph, tenant, read.DataSetId, read.Name, cancellationToken).ConfigureAwait(false)
                : await DataStore(graph, tenant, read.Parents.Count > 0 ? read.Parents[0] : read.Name, cancellationToken).ConfigureAwait(false);
            if (!admitted.IsSuccess)
            {
                return admitted;
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> DataSet(
        IDataSetImplementationConfiguration dataSet, Guid tenant, Guid? id, string? name, CancellationToken cancellationToken)
    {
        var label = string.IsNullOrWhiteSpace(name) ? id?.ToString("D", CultureInfo.InvariantCulture) ?? string.Empty : name;
        var found = id is { } stated
            ? await _dataSets.Get(stated, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)
            : await _dataSets.Get(label, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var read) || read is null)
        {
            return NotRead(dataSet, DataSetKind, label, found);
        }

        var owner = await OwnerOf(_dataSets, read.Id, cancellationToken).ConfigureAwait(false);
        if (!owner.HasSucceeded(out var ownerTenant))
        {
            return NotRead(dataSet, DataSetKind, label, owner);
        }

        return PlatformTenants.Shared.Contains(ownerTenant) ? Result.Succeeded() : Own(dataSet, tenant, DataSetKind, label, ownerTenant);
    }

    // The store is the tenant's own, and so is the connection it reads by: a tenant's store over a connection of the platform reads what that connection reaches.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> DataStore(
        IDataSetImplementationConfiguration dataSet, Guid tenant, string name, CancellationToken cancellationToken)
    {
        if (_declared is null)
        {
            return NotRead(dataSet, DataStoreKind, name, "no data store provider is registered");
        }

        var reference = await _declared.GetReference(name, cancellationToken).ConfigureAwait(false);
        if (!reference.HasSucceeded(out var stated) || stated is null)
        {
            return NotRead(dataSet, DataStoreKind, name, reference);
        }

        if (stated.DeclaredByHost)
        {
            return Refused(dataSet, tenant, DataStoreKind, name, PlatformOwner);
        }

        var stored = await _dataStores.Get(name, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var store) || store is null)
        {
            return NotRead(dataSet, DataStoreKind, name, stored);
        }

        var owner = await OwnerOf(_dataStores, store.Id, cancellationToken).ConfigureAwait(false);
        if (!owner.HasSucceeded(out var ownerTenant))
        {
            return NotRead(dataSet, DataStoreKind, name, owner);
        }

        var own = Own(dataSet, tenant, DataStoreKind, name, ownerTenant);

        // An abstract store has no connection yet, and the read refuses it by name.
        return !own.IsSuccess || store.ConnectionId is not { } connectionId
            ? own
            : await ConnectionOf(dataSet, tenant, connectionId, name, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Connection(
        IDataSetImplementationConfiguration dataSet, Guid tenant, string name, CancellationToken cancellationToken)
    {
        if (_connections is null)
        {
            return NotRead(dataSet, ConnectionKind, name, "no connection configuration provider is registered");
        }

        var found = await _connections.Get(name, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        return !found.HasSucceeded(out var connection) || connection is null
            ? NotRead(dataSet, ConnectionKind, name, found)
            : await ConnectionOf(dataSet, tenant, connection.Id, name, cancellationToken).ConfigureAwait(false);
    }

    // The connection by its id, named in a refusal by what the data set states: the connection itself, or the store that reads by it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ConnectionOf(
        IDataSetImplementationConfiguration dataSet, Guid tenant, Guid connectionId, string named, CancellationToken cancellationToken)
    {
        if (_connectionTenants is null)
        {
            return NotRead(dataSet, ConnectionKind, named, "no reading of the connections' owners is registered");
        }

        var owner = await _connectionTenants.TenantOf(connectionId, cancellationToken).ConfigureAwait(false);
        return owner.HasSucceeded(out var ownerTenant) ? Own(dataSet, tenant, ConnectionKind, named, ownerTenant) : NotRead(dataSet, ConnectionKind, named, owner);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result Own(IDataSetImplementationConfiguration dataSet, Guid tenant, string kind, string source, Guid owner)
        => owner == tenant
            ? Result.Succeeded()
            : Refused(dataSet, tenant, kind, source, PlatformTenants.Owns(owner) ? PlatformOwner : $"tenant {owner:D}");

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result Refused(IDataSetImplementationConfiguration dataSet, Guid tenant, string kind, string source, string owner)
    {
        DataSetSourceOwnersLog<DataSetSourceOwners>.SourceOfAnotherTenant(_logger, dataSet.Name, tenant.ToString("D", CultureInfo.InvariantCulture), kind, source, owner);
        return Failure.From(
            DataServiceResultCodes.ByName("DataSetSourceNotOwn"), _logger, ResultDetails.Create("dataSet", dataSet.Name, "kind", kind, "source", source));
    }

    // The read that failed is passed up with what it was for; one that found nothing states that, and a cancelled one stays cancelled.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result NotRead<T>(IDataSetImplementationConfiguration dataSet, string kind, string source, Result<T> read)
        => read.IsCancelled
            ? read.PassUp()
            : read.Caused(DataSetSourceOwnersLog<DataSetSourceOwners>.OwnerNotRead(_logger, dataSet.Name, kind, source)).PassUp();

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result NotRead(IDataSetImplementationConfiguration dataSet, string kind, string source, string reason)
        => Failure.From(DataSetSourceOwnersLog<DataSetSourceOwners>.OwnerCannotBeRead(_logger, dataSet.Name, kind, source, reason));

    // A provider that cannot say whose its members are is a failure, not a pass.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid>> OwnerOf(object provider, Guid id, CancellationToken cancellationToken)
        => provider is IDomainConfigurationProvider members
            ? await members.TenantOf(id, cancellationToken).ConfigureAwait(false)
            : Failure.From(DataSetSourceOwnersLog<DataSetSourceOwners>.OwnersNotStated(_logger, provider.GetType().Name));
}

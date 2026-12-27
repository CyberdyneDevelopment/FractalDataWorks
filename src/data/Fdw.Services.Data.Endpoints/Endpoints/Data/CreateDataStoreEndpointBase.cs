using Fdw.Services.Data;
using System;
using System.Linq;
using System.Collections.Generic;
using Fdw.Data.Abstractions.Results;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections.Validation;
using Fdw.Services.Connections.Abstractions;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.AspNetCore.Http;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;
using Fdw.Services.Configuration;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Multitenancy.Abstractions;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Generic base endpoint for creating a new data store configuration.
/// </summary>
/// <typeparam name="TConfig">The concrete data store configuration type.</typeparam>
public abstract class CreateDataStoreEndpointBase<TConfig> : CrudCreateEndpointBase<CreateDataStoreRequest, DataStoreDetailResponse>
    where TConfig : IDataStoreImplementationConfiguration
{
    private readonly IDataStoreConfigurationProvider _dataStoreProvider;
    private readonly IConnectionConfigurationProvider _connectionProvider;
    private readonly ISchemaInformationService _schema;

    /// <summary>Initializes a new instance of the <see cref="CreateDataStoreEndpointBase{TConfig}"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataStoreProvider">Saves and reads the store.</param>
    /// <param name="connectionProvider">Resolves the store's connection by name.</param>
    /// <param name="schema">Discovers the connection's schema when the store is created with <c>discover</c>.</param>
    protected CreateDataStoreEndpointBase(ILogger<CreateDataStoreEndpointBase<TConfig>> logger, IDataStoreConfigurationProvider dataStoreProvider,
        IConnectionConfigurationProvider connectionProvider, ISchemaInformationService schema) : base(logger)
    {
        _dataStoreProvider = dataStoreProvider;
        _connectionProvider = connectionProvider;
        _schema = schema;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datastores";

    /// <summary>Returns the data store name from the create request.</summary>
    protected override string GetResourceName(CreateDataStoreRequest request) => request.Name;

    /// <summary>Checks whether a data store with the requested name already exists.</summary>
    protected override async Task<IGenericResult<bool>> CheckExists(CreateDataStoreRequest request, CancellationToken ct)
    {
        var existResult = await _dataStoreProvider.Get(request.Name, ct).ConfigureAwait(false);
        return existResult.IsFailure ? existResult.ToNewResult<bool>() : GenericResult<bool>.Success(existResult.Value is not null);
    }

    /// <summary>Creates the data store configuration and persists it via IConfigurationWriter.</summary>
    protected override async Task<IGenericResult<DataStoreDetailResponse>> Create(CreateDataStoreRequest request, CancellationToken ct)
    {
        var classified = DataClassificationValidator.Validate(ClassificationsNamedBy(request), Logger);
        if (classified.IsFailure) return classified.ToNewResult<DataStoreDetailResponse>();

        // A store created with no paths declares no fields, so it names no datum types to check.
        var typed = request.Paths is null
            ? GenericResult.Success()
            : DatumTypeValidator.Validate(
                request.Paths.SelectMany(p => p.Containers).SelectMany(c => c.Fields).Select(f => f.DatumTypeId), Logger);
        if (typed.IsFailure) return typed.ToNewResult<DataStoreDetailResponse>();

        var dataTyped = request.Paths is null
            ? GenericResult.Success()
            : DataTypeValidator.Validate(
                request.Paths.SelectMany(p => p.Containers).SelectMany(c => c.Fields).Select(f => f.FrameworkDataType), Logger);
        if (dataTyped.IsFailure) return dataTyped.ToNewResult<DataStoreDetailResponse>();

        var reached = await Reached(request, ct).ConfigureAwait(false);
        if (reached.IsFailure) return reached.ToNewResult<DataStoreDetailResponse>();

        var (storeTypeName, connection) = reached.Value;

        // An absolute address in a path, container name or write endpoint would replace the connection's own address (FDW-9244).
        var addressed = await StatedAddressGate.Admit(
            _connectionProvider, connection?.Id, request.Name, StatedBy(request), Resolve<IOutboundAddressPolicy>, Logger, ct).ConfigureAwait(false);
        if (addressed.IsFailure) return addressed.ToNewResult<DataStoreDetailResponse>();

        var config = CreateConfiguration(request, connection?.Id);
        config.ClassificationId = request.ClassificationId;
        config.ShowInLineage = request.ShowInLineage;

        var narrowed = await Narrow(config, request, ct).ConfigureAwait(false);
        if (narrowed.IsFailure) return narrowed.ToNewResult<DataStoreDetailResponse>();
        config.CreatedAt = DateTimeOffset.UtcNow;

        // Stated before the tree and discovery: both ask the store type, and discovery refuses an abstract store by name (FDW-8723).
        config.Implementation = storeTypeName;

        DataStoreWorkingPaths.Apply(config, request.WorkingPaths);

        var tree = ApplyTree(config, request.Paths, storeTypeName, connection);
        if (tree.IsFailure)
        {
            return tree.ToNewResult<DataStoreDetailResponse>();
        }

        var discovered = await DiscoverWhenAsked(request, config, ct).ConfigureAwait(false);
        if (discovered.IsFailure)
        {
            return discovered.ToNewResult<DataStoreDetailResponse>();
        }

        // A workspace the request states owns the store instead of the default one, in the unit that makes it (FDW-9475).
        using var stated = StatedPlacement.State(request.OwningWorkspace, "DataStore");
        var saveResult = await _dataStoreProvider.Create(config, "DataStore", config.Implementation, config.Name, ct).ConfigureAwait(false);
        if (saveResult.IsFailure)
        {
            return saveResult.ToNewResult<DataStoreDetailResponse>();
        }

        return await Answer(config, request, ct).ConfigureAwait(false);
    }

    // The store is made in the caller's tenant, so the organizations it is narrowed to are that tenant's.
    private async Task<IGenericResult> Narrow(TConfig config, CreateDataStoreRequest request, CancellationToken ct)
    {
        var narrowed = await DataStoreVisibility.GroupFor(_dataStoreProvider, Resolve<IOrganizationConfigurationProvider>(), request.Name,
            Resolve<IAuthenticationContextAccessor>().Current?.ActiveTenantId, request.VisibleToOrganizations ?? [], Logger, ct).ConfigureAwait(false);
        if (narrowed.IsFailure) return narrowed;

        config.VisibilityGroupId = narrowed.Value;
        return GenericResult.Success();
    }

    // The store as it was saved, its paths read back.
    private async Task<IGenericResult<DataStoreDetailResponse>> Answer(TConfig config, CreateDataStoreRequest request, CancellationToken ct)
    {
        var loadResult = await _dataStoreProvider.Get(config.Name, ct).ConfigureAwait(false);
        if (loadResult.IsSuccess && loadResult.Value != null)
        {
            config.Paths = loadResult.Value.Paths;
        }
        else
        {
            DataStoreEndpointLog.CacheReloadFailed(Logger, config.Name);
        }

        var detail = MapToDetail(config, request);
        detail.WorkingPaths = DataStoreWorkingPaths.Of(config);
        return await DataStoreVisibility.Answered(_dataStoreProvider, detail, config.VisibilityGroupId, ct).ConfigureAwait(false);
    }

    // Every path, container name and write endpoint the request states, which a caller may state as an address.
    private static IEnumerable<string?> StatedBy(CreateDataStoreRequest request)
        => (request.Paths ?? []).SelectMany(path => path.Containers.SelectMany(container => new[] { container.Name, container.WriteEndpoint }).Prepend(path.PhysicalPath));

    /// <summary>Builds a concrete data store configuration from the create request. Override for type-specific fields.</summary>
    /// <param name="request">The create request.</param>
    /// <param name="connectionId">The connection the store is reached through; null for an abstract data store, which has none yet (FDW-8723).</param>
    protected abstract TConfig CreateConfiguration(CreateDataStoreRequest request, Guid? connectionId);

    // The store type the store is created as, and the connection it is reached through. A store type that declares itself abstract (FDW-8723) is
    // planned with no connection, so a connection stated with it is refused; every other store is reached through the connection the request states,
    // and its type is one that connection offers.
    private async Task<IGenericResult<(string StoreType, IConnectionImplementationConfiguration? Connection)>> Reached(CreateDataStoreRequest request, CancellationToken ct)
    {
        if (request.StoreType is { } named && DataStoreTypes.ByName(named) is { IsAbstract: true } planned)
        {
            return string.IsNullOrWhiteSpace(request.ConnectionName)
                ? GenericResult<(string, IConnectionImplementationConfiguration?)>.Success((planned.Name, null))
                : GenericResult<(string, IConnectionImplementationConfiguration?)>.Failure(
                    DataStoreEndpointLog.AbstractStoreGivenConnection(Logger, request.Name, request.ConnectionName));
        }

        // A failed read is passed up with its own code; only a connection that is not there answers ConnectionNotFound (FDW-8952).
        var connectionResult = (await _connectionProvider.Get(request.ConnectionName, ct).ConfigureAwait(false)).WhenAbsent(
            () => GenericResult<IConnectionImplementationConfiguration>.Failure(
                DataStoreEndpointLog.ConnectionNotFound(Logger, request.ConnectionName, request.Name)));
        if (connectionResult.IsFailure)
        {
            return connectionResult.ToNewResult<(string, IConnectionImplementationConfiguration?)>();
        }

        var connection = connectionResult.Value!;
        var storeType = DataStoreTypeSelection.Select(request.Name, request.StoreType, connection.Implementation, Logger);
        return storeType.IsFailure
            ? storeType.ToNewResult<(string, IConnectionImplementationConfiguration?)>()
            : GenericResult<(string, IConnectionImplementationConfiguration?)>.Success((storeType.Value!, connection));
    }

    /// <summary>Puts the requested tree - paths, their containers, and each container's fields and keys - on the configuration before it is saved.</summary>
    /// <param name="target">The configuration about to be saved.</param>
    /// <param name="paths">The paths the caller asked for, if any.</param>
    /// <param name="storeTypeName">The data store type the store is being created as, for the rules of how its containers are addressed.</param>
    /// <param name="connection">The connection the store is created over, which a container's own paging is checked against (FDW-5562); null for an abstract store.</param>
    /// <returns>Success, or the first container the store cannot take or key that could not be resolved.</returns>
    /// <remarks>
    /// Keys are resolved in two passes over every container in the request - the other keys first, then
    /// the Foreign ones - so a Foreign key may reference a key of any container in the same request,
    /// wherever it sits in the tree (FDW-920).
    /// </remarks>
    protected IGenericResult ApplyTree(
        TConfig target, IList<CreateDataStorePathRequest>? paths, string storeTypeName, IConnectionImplementationConfiguration? connection)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (paths is null || paths.Count == 0)
        {
            return GenericResult.Success();
        }

        if (ContainerRefusal(paths, DataStoreTypes.ByName(storeTypeName), connection) is { } refusal)
        {
            return refusal;
        }

        var containers = BuildPaths(target, paths);
        var all = target.Paths.SelectMany(path => path.Containers.Select(container => new ReferenceableContainer(path.Name, container))).ToList();

        foreach (var foreignPass in new[] { false, true })
        {
            foreach (var (request, container) in containers)
            {
                var keys = DataStoreContainerBuilder.Keys(
                    target.Name,
                    request.Keys.Where(k => DataStoreContainerBuilder.IsForeign(k) == foreignPass),
                    container,
                    all,
                    Logger);
                if (keys.IsFailure || keys.Value is not { } built)
                {
                    return keys;
                }

                container.Keys.AddRange(built);
            }
        }

        DataStoreEndpointLog.TreeBuiltFromRequest(
            Logger, target.Name, target.Paths.Count, all.Count, all.Sum(c => c.Container.Fields.Count));
        return GenericResult.Success();
    }

    // Every classification the request names -- the store's and each path's, container's and field's --
    // so one unknown id refuses the whole create before anything is written.
    private static IEnumerable<int> ClassificationsNamedBy(CreateDataStoreRequest request)
    {
        yield return request.ClassificationId;
        if (request.Paths is null)
            yield break;

        foreach (var path in request.Paths)
        {
            yield return path.ClassificationId;
            foreach (var container in path.Containers)
            {
                yield return container.ClassificationId;
                foreach (var field in container.Fields)
                    yield return field.ClassificationId;
            }
        }
    }

    // The first container of the tree that states a file option its format does not take, or is named with its
    // format's own extension in a store that addresses files; null when every container is one the store can read.
    // A store created with Discover set discovers with the choices its request states (FDW-3823); one left out is refused, naming it.
    private async Task<IGenericResult> DiscoverWhenAsked(CreateDataStoreRequest request, IDataStoreImplementationConfiguration config, CancellationToken ct)
    {
        if (!request.Discover)
        {
            return GenericResult.Success();
        }

        var options = DataStoreDiscoveryChoices.FromRequest(
            request.ExcludedSchemas, request.IncludeOnlySchemas, request.DiscoverViews, request.DiscoverIndexes, request.DiscoverForeignKeys,
            request.DiscoverDescriptions, request.Name, Logger);
        if (options.IsFailure)
        {
            return options;
        }

        return await _schema.DiscoverInto(config, options.Value!, refresh: false, ct).ConfigureAwait(false);
    }

    private IGenericResult? ContainerRefusal(IList<CreateDataStorePathRequest> paths, IDataStoreType storeType, IConnectionImplementationConfiguration? connection)
    {
        foreach (var container in paths.SelectMany(p => p.Containers))
        {
            if (DataStoreContainerBuilder.IdRefusal(container.Name, container.Id, Logger) is { } unidentified)
            {
                return unidentified;
            }

            var options = DataStoreContainerBuilder.FileOptionsRefusal(
                container.Name, container.Format, container.HasHeader, container.Separator, container.SheetName, Logger);
            if (options is not null)
            {
                return options;
            }

            var choices = DataStoreContainerBuilder.FormatChoicesRefusal(container.Name, container.Format, new KeyValuePair<string, object?>[]
                {
                    new(nameof(container.ContinueOnError), container.ContinueOnError),
                    new(nameof(container.PropertyNameCaseInsensitive), container.PropertyNameCaseInsensitive),
                    new(nameof(container.SkipValidation), container.SkipValidation),
                    new(nameof(container.UseElementContent), container.UseElementContent),
                    new(nameof(container.IncludeAttributes), container.IncludeAttributes),
                    new(nameof(container.RootElementName), container.RootElementName),
                    new(nameof(container.RowElementName), container.RowElementName),
                    new(nameof(container.OmitXmlDeclaration), container.OmitXmlDeclaration),
                    new(nameof(container.ContainsQuotedFields), container.ContainsQuotedFields),
                    new(nameof(container.Trim), container.Trim),
                    new(nameof(container.QuoteChar), container.QuoteChar),
                    new(nameof(container.WriteByteOrderMark), container.WriteByteOrderMark),
                    new(nameof(container.NeutralizeFormulas), container.NeutralizeFormulas),
                }, Logger);
            if (choices is not null)
            {
                return choices;
            }

            var target = DataStoreContainerWriteTarget.Refusal(
                container.Name, container.WriteEndpoint, container.WriteMethod, container.WriteContentType, Logger);
            if (target is not null)
            {
                return target;
            }

            var named = DataStoreContainerBuilder.NameRefusal(container.Name, container.Format, storeType.AddressesContainersAsFiles, Logger);
            if (named is not null)
            {
                return named;
            }

            var paging = ContainerPagingBuilder.Refusal(
                storeType, connection, container.Name, ContainerPagingBuilder.StyleOf(container.PagingStyle), ContainerPagingBuilder.Stated(container.PagingSettings), Logger);
            if (paging is not null)
            {
                return paging;
            }
        }

        return null;
    }

    private static List<(CreateDataStorePathContainerRequest Request, DataContainerConfiguration Container)> BuildPaths(
        TConfig target, IList<CreateDataStorePathRequest> paths)
    {
        var containers = new List<(CreateDataStorePathContainerRequest Request, DataContainerConfiguration Container)>();
        target.Paths = [];
        foreach (var pathRequest in paths)
        {
            var path = new DataPathConfiguration
            {
                Name = pathRequest.Name,
                PathValue = pathRequest.PhysicalPath,
                Description = pathRequest.Description,
                ClassificationId = pathRequest.ClassificationId,
            };

            foreach (var containerRequest in pathRequest.Containers)
            {
                var container = new DataContainerConfiguration
                {
                    Id = containerRequest.Id,
                    Name = containerRequest.Name,
                    TypeId = containerRequest.ContainerType,
                    Format = containerRequest.Format,
                    RecordSelector = containerRequest.RecordSelector,
                    FlattenNestedObjects = containerRequest.FlattenNestedObjects,
                    FlattenSeparator = containerRequest.FlattenSeparator,
                    HasHeader = containerRequest.HasHeader,
                    Separator = containerRequest.Separator,
                    SheetName = containerRequest.SheetName,
                    ContinueOnError = containerRequest.ContinueOnError,
                    PropertyNameCaseInsensitive = containerRequest.PropertyNameCaseInsensitive,
                    SkipValidation = containerRequest.SkipValidation,
                    UseElementContent = containerRequest.UseElementContent,
                    IncludeAttributes = containerRequest.IncludeAttributes,
                    RootElementName = containerRequest.RootElementName,
                    RowElementName = containerRequest.RowElementName,
                    OmitXmlDeclaration = containerRequest.OmitXmlDeclaration,
                    ContainsQuotedFields = containerRequest.ContainsQuotedFields,
                    Trim = containerRequest.Trim,
                    QuoteChar = containerRequest.QuoteChar,
                    WriteByteOrderMark = containerRequest.WriteByteOrderMark,
                    NeutralizeFormulas = containerRequest.NeutralizeFormulas,
                    WriteEndpoint = containerRequest.WriteEndpoint,
                    WriteMethod = containerRequest.WriteMethod,
                    WriteContentType = containerRequest.WriteContentType,
                    ClassificationId = containerRequest.ClassificationId,
                    Fields = DataStoreContainerBuilder.Fields(containerRequest.Fields),
                };
                ContainerPagingBuilder.Apply(
                    container, ContainerPagingBuilder.StyleOf(containerRequest.PagingStyle), ContainerPagingBuilder.Stated(containerRequest.PagingSettings));
                path.Containers.Add(container);
                containers.Add((containerRequest, container));
            }

            target.Paths.Add(path);
        }

        return containers;
    }
    /// <summary>Maps the saved configuration to a detail DTO. Override for type-specific fields.</summary>
    protected abstract DataStoreDetailResponse MapToDetail(TConfig savedConfig, CreateDataStoreRequest request);

    /// <summary>Sends a 201 Created response with the data store detail.</summary>
    protected override Task SendCreatedResponse(DataStoreDetailResponse detail, CancellationToken ct)
    {
        return Send.ResponseAsync(detail, 201, ct);
    }

}

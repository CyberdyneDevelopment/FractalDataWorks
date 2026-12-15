using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data;
using Fdw.Services.Workspaces;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Base endpoint for retrieving a specific container by data store, path, and container name.
/// </summary>
public abstract class GetContainerEndpointBase : CrudGetEndpointBase<GetContainerRequest, DataStoreContainerDetailDto>
{
    private readonly IDataStoreConfigurationProvider _dataStoreProvider;
    private readonly IConnectionConfigurationProvider _connectionProvider;

    /// <summary>Initializes a new instance of the <see cref="GetContainerEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataStoreProvider">Reads the store, its paths, containers and fields.</param>
    /// <param name="connectionProvider">Reads the connection of the container's data store, which its paging is laid over (FDW-5562).</param>
    protected GetContainerEndpointBase(
        ILogger<GetContainerEndpointBase> logger, IDataStoreConfigurationProvider dataStoreProvider, IConnectionConfigurationProvider connectionProvider) : base(logger)
    {
        _dataStoreProvider = dataStoreProvider;
        _connectionProvider = connectionProvider;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datastore-containers";

    /// <summary>Returns the container identifier as a composite key.</summary>
    protected override string GetResourceIdentifier(GetContainerRequest request) =>
        $"{request.Name}/{request.PathName}/{request.ContainerName}";

    /// <summary>Finds a container by data store, path, and container name, with its fields.</summary>
    /// <remarks>
    /// Reads down one branch of the store: its paths as records, the named path's containers as
    /// records, then the named container's fields. The store's other paths and containers are never
    /// composed (FDW-951). A store that does not exist fails as not found; a path or container that
    /// does not exist answers 404.
    /// </remarks>
    protected override async Task<IGenericResult<DataStoreContainerDetailDto?>> FindByIdentifier(GetContainerRequest request, CancellationToken ct)
    {
        var paths = await _dataStoreProvider.Get<DataPathConfiguration>(request.Name, ConfigurationLevels.RecordOnly, ct).ConfigureAwait(false);
        if (paths.IsFailure) return paths.ToNewResult<DataStoreContainerDetailDto?>();

        var path = paths.Value!.FirstOrDefault(p => string.Equals(p.Name, request.PathName, StringComparison.OrdinalIgnoreCase));
        if (path is null)
            return GenericResult<DataStoreContainerDetailDto?>.Success(null);

        var containers = await _dataStoreProvider.Get<DataPathConfiguration, DataContainerConfiguration>(
            request.Name, path.Id, ConfigurationLevels.RecordOnly, ct).ConfigureAwait(false);
        if (containers.IsFailure) return containers.ToNewResult<DataStoreContainerDetailDto?>();

        var container = containers.Value!.FirstOrDefault(c => string.Equals(c.Name, request.ContainerName, StringComparison.OrdinalIgnoreCase));
        if (container is null)
            return GenericResult<DataStoreContainerDetailDto?>.Success(null);

        var fields = await ContainerFields.Get(_dataStoreProvider, request.Name, container.Id, ct).ConfigureAwait(false);
        if (fields.IsFailure)
            return fields.ToNewResult<DataStoreContainerDetailDto?>();

        var store = await _dataStoreProvider.Get(request.Name, ConfigurationLevels.RecordOnly, ct).ConfigureAwait(false);
        if (store.IsFailure || store.Value is null)
            return store.ToNewResult<DataStoreContainerDetailDto?>();

        var paging = await ContainerPagingBuilder.Detail(_dataStoreProvider, _connectionProvider, store.Value, container, Logger, ct).ConfigureAwait(false);
        if (paging.IsFailure)
            return paging.ToNewResult<DataStoreContainerDetailDto?>();

        var detail = MapToDetail(container, fields.Value!);
        detail.Paging = paging.Value;
        var shown = await DataStoreItemOwnerReads.Show(
            Resolve<IDataStoreItemOwnership>(),
            [DataStoreItemOwnerReads.Container(store.Value.Id, request.Name, path.Id, path.Name, container.Id, container.Name, detail)], ct).ConfigureAwait(false);
        if (shown.IsFailure) return shown.ToNewResult<DataStoreContainerDetailDto?>();

        // Where it came from when it was promoted into its workspace (FDW-8984).
        var promoted = await PromotedFromReads.Show(Resolve<IPromotionSources>(), DataContainerResourceKind.KindName, detail, ct).ConfigureAwait(false);
        return promoted.IsFailure
            ? promoted.ToNewResult<DataStoreContainerDetailDto?>()
            : GenericResult<DataStoreContainerDetailDto?>.Success(detail);
    }

    /// <summary>Maps a container configuration and its fields to a detail DTO.</summary>
    /// <param name="container">The container, read as a record.</param>
    /// <param name="fields">The container's fields.</param>
    /// <returns>The detail DTO.</returns>
    protected virtual DataStoreContainerDetailDto MapToDetail(DataContainerConfiguration container, IList<DataStoreFieldResponse> fields)
    {
        return new DataStoreContainerDetailDto
        {
            Id = container.Id,
            Name = container.Name,
            ContainerType = container.TypeId ?? string.Empty,
            Description = container.Description,
            ClassificationId = container.ClassificationId,
            Format = container.Format,
            HasHeader = container.HasHeader,
            Separator = container.Separator,
            SheetName = container.SheetName,
            ContinueOnError = container.ContinueOnError,
            PropertyNameCaseInsensitive = container.PropertyNameCaseInsensitive,
            SkipValidation = container.SkipValidation,
            UseElementContent = container.UseElementContent,
            IncludeAttributes = container.IncludeAttributes,
            RootElementName = container.RootElementName,
            RowElementName = container.RowElementName,
            OmitXmlDeclaration = container.OmitXmlDeclaration,
            ContainsQuotedFields = container.ContainsQuotedFields,
            Trim = container.Trim,
            QuoteChar = container.QuoteChar,
            WriteByteOrderMark = container.WriteByteOrderMark,
            NeutralizeFormulas = container.NeutralizeFormulas,
            WriteEndpoint = container.WriteEndpoint,
            WriteMethod = container.WriteMethod,
            WriteContentType = container.WriteContentType,
            HasPagingOverride = !string.IsNullOrWhiteSpace(container.PagingStyle),
            PagingStyle = container.PagingStyle,
            Fields = fields
        };
    }
}

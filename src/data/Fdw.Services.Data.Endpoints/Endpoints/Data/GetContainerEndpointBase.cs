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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<DataStoreContainerDetailDto?>> FindByIdentifier(GetContainerRequest request, CancellationToken ct)
    {
        var paths = await _dataStoreProvider.Get<DataPathConfiguration>(request.Name, ConfigurationLevels.RecordOnly, ct).ConfigureAwait(false);
        if (!paths.HasSucceeded(out var pathsValue)) return paths.PassUp<DataStoreContainerDetailDto?>();

        var path = pathsValue!.FirstOrDefault(p => string.Equals(p.Name, request.PathName, StringComparison.OrdinalIgnoreCase));
        if (path is null)
            return Result<DataStoreContainerDetailDto?>.NoValue();

        var containers = await _dataStoreProvider.Get<DataPathConfiguration, DataContainerConfiguration>(
            request.Name, path.Id, ConfigurationLevels.RecordOnly, ct).ConfigureAwait(false);
        if (!containers.HasSucceeded(out var containersValue)) return containers.PassUp<DataStoreContainerDetailDto?>();

        var container = containersValue!.FirstOrDefault(c => string.Equals(c.Name, request.ContainerName, StringComparison.OrdinalIgnoreCase));
        if (container is null)
            return Result<DataStoreContainerDetailDto?>.NoValue();

        var fields = await ContainerFields.Get(_dataStoreProvider, request.Name, container.Id, ct).ConfigureAwait(false);
        if (!fields.HasSucceeded(out var fieldsValue))
            return fields.PassUp<DataStoreContainerDetailDto?>();

        var store = await _dataStoreProvider.Get(request.Name, ConfigurationLevels.RecordOnly, ct).ConfigureAwait(false);
        if (!store.HasSucceeded(out var storeValue) || storeValue is null)
            return store.PassUp<DataStoreContainerDetailDto?>();

        var paging = await ContainerPagingBuilder.Detail(_dataStoreProvider, _connectionProvider, storeValue, container, Logger, ct).ConfigureAwait(false);
        if (!paging.HasSucceeded(out var pagingValue))
            return paging.PassUp<DataStoreContainerDetailDto?>();

        var detail = MapToDetail(container, fieldsValue!);
        detail.Paging = pagingValue;
        var shown = await DataStoreItemOwnerReads.Show(
            Resolve<IDataStoreItemOwnership>(),
            [DataStoreItemOwnerReads.Container(storeValue.Id, request.Name, path.Id, path.Name, container.Id, container.Name, detail)], ct).ConfigureAwait(false);
        if (shown.IsFailure || shown.IsCancelled) return shown.PassUp<DataStoreContainerDetailDto?>();

        // Where it came from when it was promoted into its workspace (FDW-8984).
        var promoted = await PromotedFromReads.Show(Resolve<IPromotionSources>(), DataContainerItemType.KindName, detail, ct).ConfigureAwait(false);
        return !promoted.IsSuccess
            ? promoted.PassUp<DataStoreContainerDetailDto?>()
            : Result<DataStoreContainerDetailDto?>.Succeeded(detail);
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

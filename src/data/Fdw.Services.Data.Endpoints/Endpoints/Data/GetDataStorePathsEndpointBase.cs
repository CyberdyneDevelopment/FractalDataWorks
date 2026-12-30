using System.Collections.Generic;
using System;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.AspNetCore.Http;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Base endpoint for retrieving paths for a specific data store.
/// </summary>
public abstract class GetDataStorePathsEndpointBase : CrudGetEndpointBase<DataStoreNameRequest, List<DataStorePathResponse>>
{
    private readonly IDataStoreConfigurationProvider _dataStoreProvider;

    /// <summary>Initializes a new instance of the <see cref="GetDataStorePathsEndpointBase"/> class.</summary>
    protected GetDataStorePathsEndpointBase(ILogger<GetDataStorePathsEndpointBase> logger, IDataStoreConfigurationProvider dataStoreProvider) : base(logger)
    {
        _dataStoreProvider = dataStoreProvider;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datastores";

    /// <summary>Returns the data store name as the resource identifier.</summary>
    protected override string GetResourceIdentifier(DataStoreNameRequest request) => request.Name;

    /// <summary>Finds a data store by name and returns its paths, each with its containers.</summary>
    /// <remarks>
    /// Reads the store's paths and their containers as records only, not the store's other collections
    /// and not the containers' fields: a container's fields are read when it is opened (FDW-951). A
    /// store that does not exist fails as not found.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<List<DataStorePathResponse>?>> FindByIdentifier(DataStoreNameRequest request, CancellationToken ct)
    {
        var containers = QueryFlag.Read(HttpContext, "containers", Logger, whenAbsent: true);
        if (!containers.HasSucceeded(out var containersValue))
            return containers.PassUp<List<DataStorePathResponse>?>();

        // Without containers the paths are read as records only: the containers are not read to be left out (FDW-1194).
        var level = containersValue ? ConfigurationLevels.Children : ConfigurationLevels.RecordOnly;
        var paths = await _dataStoreProvider.Get<DataPathConfiguration>(request.Name, level, ct).ConfigureAwait(false);
        if (!paths.HasSucceeded(out var pathsValue))
            return paths.PassUp<List<DataStorePathResponse>?>();

        var store = await DataStoreItemOwnerReads.Store(_dataStoreProvider, request.Name, Logger, ct).ConfigureAwait(false);
        if (!store.HasSucceeded(out var storeValue))
            return store.PassUp<List<DataStorePathResponse>?>();

        var mapped = pathsValue!.Select(MapPath).ToList();
        var shown = await DataStoreItemOwnerReads.Show(
            Resolve<IDataStoreItemOwnership>(), DataStoreItemOwnerReads.Paths(storeValue!.Id, request.Name, mapped), ct).ConfigureAwait(false);
        return !shown.IsSuccess
            ? shown.PassUp<List<DataStorePathResponse>?>()
            : Result<List<DataStorePathResponse>?>.Succeeded(mapped);
    }

    /// <summary>Maps a path configuration to a path DTO.</summary>
    protected virtual DataStorePathResponse MapPath(DataPathConfiguration path)
    {
        return new DataStorePathResponse
        {
            Id = path.Id,
            Name = path.Name,
            PathType = path.PathType ?? string.Empty,
            PathValue = path.PathValue,
            Description = path.Description,
            ClassificationId = path.ClassificationId,
            Containers = path.Containers.Select(MapContainer).ToList()
        };
    }

    /// <summary>Maps a container configuration to a container summary DTO.</summary>
    protected virtual DataStoreContainerResponse MapContainer(DataContainerConfiguration container)
    {
        return new DataStoreContainerResponse
        {
            Id = container.Id,
            Name = container.Name,
            ContainerType = container.TypeId ?? string.Empty,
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
        };
    }

    /// <summary>
    /// Sends the paths with their containers, or without them when the caller asks with <c>?containers=false</c> (FDW-1194).
    /// </summary>
    /// <param name="found">The store's paths.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task representing the send.</returns>
    /// <remarks>
    /// The paths are sent as <see cref="DataStorePathSummaryResponse"/>, which has no containers member, so a path is never
    /// described as having none because they were not asked for. Absent, <c>containers</c> is true and the paths are sent as
    /// they always were.
    /// </remarks>
    protected override async Task SendFound(List<DataStorePathResponse> found, CancellationToken ct)
    {
        var containers = QueryFlag.Read(HttpContext, "containers", Logger, whenAbsent: true);
        if (!containers.HasSucceeded(out var containersValue))
        {
            await SendErrorResponse(containers.PassUp(), ct).ConfigureAwait(false);
            return;
        }

        if (containersValue)
        {
            await base.SendFound(found, ct).ConfigureAwait(false);
            return;
        }

        var paths = found.Select(path => new DataStorePathSummaryResponse
        {
            Id = path.Id,
            Name = path.Name,
            PathType = path.PathType,
            PathValue = path.PathValue,
            Description = path.Description,
            ClassificationId = path.ClassificationId,
            Owner = path.Owner,
            MaySetOwner = path.MaySetOwner,
            MayReleaseOwner = path.MayReleaseOwner,
            OwnerChangeByOverride = path.OwnerChangeByOverride,
            OwnerChangeRecorded = path.OwnerChangeRecorded,
        }).ToList();

        await Send.ResultAsync(TypedResults.Json(paths)).ConfigureAwait(false);
    }
}

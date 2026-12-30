using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Base endpoint for listing the containers across all data stores, one page at a time (FDW-2311).
/// </summary>
/// <remarks>
/// <c>GET /datastore-containers?q=&amp;skip=&amp;take=&amp;total=true</c>. A page is the page's rows of the containers table in container-name order and the
/// names of the path and store above each of them, so the cost of a page does not grow with the number of containers. <c>q</c> finds text in the
/// container's name and its kind in the way <c>?match=</c> names; <c>?id=</c> keeps the containers with those ids; <c>?total=true</c> adds how many
/// containers the search keeps. The containers' fields, keys and path policies are not composed to list them (FDW-951): a container's fields are
/// read on their own route, when it is opened. The page's owners and what the caller may do about each are read for the page as a whole
/// (FDW-8015), in reads that do not grow with the number of containers.
/// <para>
/// <c>q</c> also looks in the container's description and the descriptions of its fields and keys, as far as the <c>DescriptionSearchReach</c> setting
/// reaches, in the page's one query, and each container's description is read with its row (FDW-8144). A description is read under
/// <c>datastores:read</c>, which this list does not ask: for a caller who does not pass it, descriptions are neither shown nor searched, and the page
/// says so with <c>leftOut: ["description"]</c>.
/// </para>
/// </remarks>
public abstract class ListDataStoreContainersEndpointBase : CrudPageEndpointBase<DataStoreContainerWithPathDto, DataStoreContainerWithPathDto>
{
    // The policy the descriptions of containers, fields and keys are read under: the data store's, as every data store read route applies it.
    private const string DescriptionPolicy = "datastores:read";

    private const string DescriptionMember = "description";

    private readonly IDataStoreContainerPages _pages;
    private readonly IAuthorizationService _authorization;

    /// <summary>Initializes a new instance of the <see cref="ListDataStoreContainersEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="pages">Reads a page of containers with the names above them.</param>
    /// <param name="authorization">Asks whether the caller may read what the descriptions are read under.</param>
    protected ListDataStoreContainersEndpointBase(
        ILogger<ListDataStoreContainersEndpointBase> logger, IDataStoreContainerPages pages, IAuthorizationService authorization) : base(logger)
    {
        _pages = pages;
        _authorization = authorization;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datastore-containers";

    /// <inheritdoc />
    protected override string EndpointSummary => "List the containers of all data stores";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of the containers across all data stores in container-name order, with the name of the path and the store each sits under. " +
        "?q= finds text in the container name and kind as ?match= says, and in the descriptions of the container, its fields and its keys as far as " +
        "the DescriptionSearchReach setting reaches; each container carries its description. A caller without datastores:read is neither shown " +
        "descriptions nor searched in them, and leftOut says so. ?total=true adds how many containers match in all. hasMore says whether another page follows.";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ConfigurationPage<DataStoreContainerWithPathDto>>> LoadPage(PaginatedListRequest paging, CancellationToken ct)
    {
        var described = (await _authorization.AuthorizeAsync(HttpContext.User, null, DescriptionPolicy).ConfigureAwait(false)).Succeeded;
        LeftOut = described ? null : [DescriptionMember];
        if (!described)
            DataStoreEndpointLog<CrudPageEndpointBase<DataStoreContainerWithPathDto, DataStoreContainerWithPathDto>>.ContainerDescriptionsLeftOut(Logger, DescriptionPolicy);

        var read = await _pages.Page(Search.IdFilter("Id")?.Root, Search.Search, described, paging.Skip, paging.Take, Search.IncludeTotal, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } page)
        {
            return read.PassUp<ConfigurationPage<DataStoreContainerWithPathDto>>();
        }

        var answers = page.Entries.Select(entry => (Entry: entry, Answer: Mapped(entry))).ToList();
        var shown = await DataStoreItemOwnerReads.Show(
            Resolve<IDataStoreItemOwnership>(),
            [.. answers.Select(answer => DataStoreItemOwnerReads.Container(
                answer.Entry.DataStoreId, answer.Entry.DataStoreName, answer.Entry.PathId, answer.Entry.PathName,
                answer.Entry.Id, answer.Entry.ContainerName, answer.Answer))],
            ct).ConfigureAwait(false);
        if (!shown.IsSuccess)
        {
            return shown.PassUp<ConfigurationPage<DataStoreContainerWithPathDto>>();
        }

        return Result<ConfigurationPage<DataStoreContainerWithPathDto>>.Succeeded(new ConfigurationPage<DataStoreContainerWithPathDto>(
            paging.Skip, paging.Take, page.HasMore, _ => answers.Select(answer => answer.Answer).ToAsyncEnumerable(), page.Total));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<DataStoreContainerWithPathDto>> ToSummary(DataStoreContainerWithPathDto item, CancellationToken ct) =>
        Task.FromResult(Result<DataStoreContainerWithPathDto>.Succeeded(item));

    private static DataStoreContainerWithPathDto Mapped(DataStoreContainerEntry entry) => new()
    {
        Id = entry.Id,
        DataStoreName = entry.DataStoreName,
        PathName = entry.PathName,
        ContainerName = entry.ContainerName,
        ContainerType = entry.ContainerType,
        Description = entry.Description,
        ClassificationId = entry.ClassificationId,
    };
}

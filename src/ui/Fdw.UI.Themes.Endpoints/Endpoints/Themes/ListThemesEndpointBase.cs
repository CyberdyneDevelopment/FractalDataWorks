using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.AspNetCore.Http;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.UI.Themes.Endpoints;

/// <summary>
/// Base endpoint to list all available UI themes.
/// Subclasses override <see cref="LoadThemes"/> to provide the theme data.
/// </summary>
/// <typeparam name="TSummary">The theme summary DTO type.</typeparam>
public abstract class ListThemesEndpointBase<TSummary> : EndpointWithoutRequest<PaginatedResponse<TSummary>>
    where TSummary : class
{
    /// <summary>Initializes a new instance of the <see cref="ListThemesEndpointBase{TSummary}"/> class.</summary>
    protected ListThemesEndpointBase(ILogger<ListThemesEndpointBase<TSummary>> logger)
    {
        Logger = logger;
    }

    /// <summary>Gets the resource name used for routing and policies.</summary>
    protected virtual string ResourceName => "themes";

    /// <summary>Gets the authorization policy name for read operations.</summary>
    protected virtual string ReadPolicy => "configurations:read";

    /// <summary>Gets the logger instance. Resolved during HandleAsync.</summary>
    protected new ILogger<ListThemesEndpointBase<TSummary>> Logger { get; }

    /// <summary>Configures the endpoint route, policies, and OpenAPI metadata.</summary>
    public override void Configure()
    {
        Get($"/{ResourceName}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ReadPolicy);
#endif
        Summary(s =>
        {
            s.Summary = $"List available {ResourceName}";
            s.Description = $"Returns the available UI {ResourceName}, paged. ?q= finds text in the name and the description, as far as the " +
                "DescriptionSearchReach setting reaches, in the one query that reads them; ?match= says how the text is compared; ?id= keeps those ids.";
        });
    }

    /// <summary>Returns a list of all available themes.</summary>
    public override async Task HandleAsync(CancellationToken ct)
    {
        var paging = await PaginationQuery.Parse(HttpContext, Logger, ct).ConfigureAwait(false);
        if (!paging.HasSucceeded(out var pagingValue))
        {
            var (statusCode, errorResponse) = ResultHttpStatusMapper.Map(paging, HttpContext);
            await Send.ResultAsync(TypedResults.Json(errorResponse, statusCode: statusCode)).ConfigureAwait(false);
            return;
        }

        var themes = await Selected(ct).ConfigureAwait(false);
        if (!themes.HasSucceeded(out var themesValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(themes, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (themesValue is not { } loaded)
        {
            // A success with no value is answered with the named failure that says so, never as a success the mapper cannot read.
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(themes.NoValueReason()), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(pagingValue!.Apply(loaded), ct).ConfigureAwait(false);
    }

    /// <summary>Loads the themes a request selects.</summary>
    /// <param name="search">What the request asks for: <c>?q=</c> and <c>?match=</c>, which the theme provider's one query searches, and <c>?id=</c> (FDW-8147).</param>
    /// <param name="ct">The request's cancellation token.</param>
    /// <returns>The themes, or the failure the route answers with its code and status (FDW-8232).</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result<IReadOnlyList<TSummary>>> LoadThemes(ListSearch search, CancellationToken ct);

    // The themes the request selects; a search the request states wrongly is refused before anything is read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<TSummary>>> Selected(CancellationToken ct)
    {
        var search = ListSearch.Parse(HttpContext, Logger);
        return !search.HasSucceeded(out var searchValue) || searchValue is not { } asked
            ? search.PassUp<IReadOnlyList<TSummary>>()
            : await LoadThemes(asked, ct).ConfigureAwait(false);
    }
}

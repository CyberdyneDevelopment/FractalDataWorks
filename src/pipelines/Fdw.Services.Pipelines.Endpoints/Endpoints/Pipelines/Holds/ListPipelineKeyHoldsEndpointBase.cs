using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Runs;
using Fdw.Services.Users;
using Fdw.Web.Endpoints.Contracts;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Lists the held keys of the caller's tenant (FDW-8012): <c>GET /pipeline-keys/holds</c>, the oldest hold first, a page at a time. Each says the key, who placed the hold, when and why, so a hold that was
/// placed can be found and released.
/// </summary>
/// <remarks>
/// The tenant is the caller's own active tenant (its token's claim), never read from the request, a platform administrator's included, as placing and releasing a hold are. The permission is <c>pipelines:read</c>:
/// the run queue answers the same holder and reason under it, and placing and releasing stay <c>pipelines:hold</c>. The page is sized by the pagination settings, as every list is.
/// </remarks>
public abstract class ListPipelineKeyHoldsEndpointBase : Endpoint<ListPipelineKeyHoldsRequest, PaginatedResponse<PipelineKeyHoldResponse>>
{
    private readonly IPipelineKeyHolds _holds;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly PersonNames _people;

    /// <summary>Initializes a new instance of the <see cref="ListPipelineKeyHoldsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="holds">Reads the holds.</param>
    /// <param name="authentication">Says who the caller is.</param>
    /// <param name="users">Reads the persons who placed the holds.</param>
    /// <param name="authorization">Asks whether the caller may read users.</param>
    protected ListPipelineKeyHoldsEndpointBase(ILogger<ListPipelineKeyHoldsEndpointBase> logger, IPipelineKeyHolds holds, IAuthenticationContextAccessor authentication, IUserConfigurationProvider users, IAuthorizationService authorization)
    {
        EndpointLogger = logger;
        _holds = holds;
        _authentication = authentication;
        _people = new PersonNames(users, authorization, logger.ForOwner<PersonNames>());
    }

    /// <summary>Gets the logger.</summary>
    protected ILogger<ListPipelineKeyHoldsEndpointBase> EndpointLogger { get; }

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/pipeline-keys/holds");
        Policies("pipelines:read");
        Summary(s =>
        {
            s.Summary = "List the held keys";
            s.Description = "The holds that stand in the caller's tenant, the oldest first, a page at a time: the key, who placed the hold, when and why. The key is the text to release the hold by. The holder's name is shown to a caller who may read users (heldByNameState says NotPermitted otherwise, NotVisible for a person the caller is not shown).";
        });
    }

    /// <inheritdoc />
    public override async Task HandleAsync(ListPipelineKeyHoldsRequest req, CancellationToken ct)
    {
        if (RunTenant.Of(_authentication.Current) is not { } tenant)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(PipelineRunClaimLog<ListPipelineKeyHoldsEndpointBase>.HoldsCallerHasNoTenant(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var paging = await PaginationQuery.ResolvePage(HttpContext, EndpointLogger, req.Page, req.PageSize, ct).ConfigureAwait(false);
        if (!paging.HasSucceeded(out var pagingValue) || pagingValue is not { } page)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(paging, HttpContext)).ConfigureAwait(false);
            return;
        }

        var listed = await _holds.List(tenant, page.Skip, page.Take, ct).ConfigureAwait(false);
        if (!listed.HasSucceeded(out var listedValue) || listedValue is not { } holds)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(listed, HttpContext)).ConfigureAwait(false);
            return;
        }

        var people = await _people.Read([.. holds.Holds.Select(hold => hold.HeldBy)], User, ct).ConfigureAwait(false);
        if (!people.HasSucceeded(out var peopleValue) || peopleValue is not { } names)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(people, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(
            new PaginatedResponse<PipelineKeyHoldResponse>
            {
                Items = [.. holds.Holds.Select(names.Answer)],
                Page = req.Page,
                PageSize = page.Take,
                TotalCount = holds.Total,
            },
            ct).ConfigureAwait(false);
    }
}

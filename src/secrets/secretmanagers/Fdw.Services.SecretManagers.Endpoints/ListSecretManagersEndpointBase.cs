using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.SecretManagers;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.AspNetCore.Http;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Web.RestEndpoints.Security;

namespace Fdw.Services.SecretManagers.Endpoints;

/// <summary>
/// Base endpoint for listing all configured secret managers.
/// Route: GET /secret-managers
/// </summary>
public abstract class ListSecretManagersEndpointBase : EndpointWithoutRequest<PaginatedResponse<SecretManagerSummaryResponse>>
{
    private readonly IDomainMemberPageProvider<ISecretManagerImplementationConfiguration> _secretManagers;
    private readonly ILogger<ListSecretManagersEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListSecretManagersEndpointBase"/> class.
    /// </summary>
    /// <param name="secretManagers">Reads the secret managers a search selects, in one query (FDW-8147).</param>
    /// <param name="logger">The logger.</param>
    protected ListSecretManagersEndpointBase(
        IDomainMemberPageProvider<ISecretManagerImplementationConfiguration> secretManagers,
        ILogger<ListSecretManagersEndpointBase> logger)
    {
        _secretManagers = secretManagers;
        _logger = logger ?? NullLogger<ListSecretManagersEndpointBase>.Instance;
    }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/secret-managers");
        // Secret managers are the platform's, owned by the system tenant: only a platform administrator lists, reads
        // or changes one. A tenant never touches a secret manager or a secret; a connection's credentials are set
        // through the connection (FDW-1086).
        Policies(AuthConstants.PlatformAdminPolicy);
        Summary(s =>
        {
            s.Summary = "List secret managers";
            s.Description = "Returns the configured secret managers with their type, paged. ?q= finds text in the name and the description, as far as the " +
                "DescriptionSearchReach setting reaches, in the one query that reads them; ?match= says how the text is compared; ?id= keeps those ids. The list " +
                "shows no description.";
        });
        ConfigureEndpoint();
    }

    /// <summary>Override to add Tags or other endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint() { }

    /// <inheritdoc/>
    public override async Task HandleAsync(CancellationToken ct)
    {
        SecretManagerEndpointLog<ListSecretManagersEndpointBase>.ListingSecretManagers(_logger);

        // The platform's own managers are rows of the system tenant, which only the system context reads (FDW-9246): a platform administrator reads them in the
        // platform's scope, every other caller in its own session under the tenant row policy (PlatformAdministratorScope, the reservation's own test).
        Result<IReadOnlyList<ISecretManagerImplementationConfiguration>> selected;
        using (PlatformAdministratorScope.Enter(
            "GET /secret-managers", User, Resolve<ISystemRoleConfiguration>(), Resolve<IAuthenticationContextAccessor>(), _logger))
        {
            selected = await Selected(ct).ConfigureAwait(false);
        }

        if (!selected.HasSucceeded(out var selectedValue) || selectedValue is not { } managers)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(selected, HttpContext)).ConfigureAwait(false);
            return;
        }

        var configs = managers
            .Select(c => new SecretManagerSummaryResponse
            {
                Name = c.Name,
                SecretManagerType = c.Implementation,
            })
            .ToList();

        SecretManagerEndpointLog<ListSecretManagersEndpointBase>.SecretManagersListed(_logger, configs.Count);
        var paging = await PaginationQuery.Parse(HttpContext, _logger, ct).ConfigureAwait(false);
        if (!paging.HasSucceeded(out var pagingValue))
        {
            var (statusCode, errorResponse) = ResultHttpStatusMapper.Map(paging, HttpContext);
            await Send.ResultAsync(TypedResults.Json(errorResponse, statusCode: statusCode)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(pagingValue!.Apply(configs), ct).ConfigureAwait(false);
    }

    // The secret managers the request's search selects, searched in the one query that reads them (FDW-8147). A search the request states wrongly is refused
    // before anything is read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<ISecretManagerImplementationConfiguration>>> Selected(CancellationToken ct)
    {
        var search = ListSearch.Parse(HttpContext, _logger);
        if (!search.HasSucceeded(out var searchValue) || searchValue is not { } asked)
            return search.PassUp<IReadOnlyList<ISecretManagerImplementationConfiguration>>();

        return await _secretManagers.ReadEvery(
            asked.Ids, asked.Search, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.Whole, ct).ConfigureAwait(false);
    }
}

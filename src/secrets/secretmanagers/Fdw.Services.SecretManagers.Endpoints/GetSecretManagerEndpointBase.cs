using System;
using System.Linq;
using Fdw.Results;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Fdw.Services.SecretManagers;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Endpoints.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Web.RestEndpoints.Security;

namespace Fdw.Services.SecretManagers.Endpoints;

/// <summary>
/// Base endpoint for getting a specific secret manager by name.
/// Route: GET /secret-managers/{Name}
/// </summary>
public abstract class GetSecretManagerEndpointBase : Endpoint<GetSecretManagerRequest, SecretManagerDetailResponse>
{
    private readonly ISecretManagerConfigurationProvider _configProvider;
    private readonly IDescriptionReader _descriptions;
    private readonly ILogger<GetSecretManagerEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetSecretManagerEndpointBase"/> class.
    /// </summary>
    protected GetSecretManagerEndpointBase(
        ISecretManagerConfigurationProvider configProvider,
        IDescriptionReader descriptions,
        ILogger<GetSecretManagerEndpointBase> logger)
    {
        _configProvider = configProvider;
        _descriptions = descriptions;
        _logger = logger ?? NullLogger<GetSecretManagerEndpointBase>.Instance;
    }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/secret-managers/{Name}");
        // Secret managers are the platform's, owned by the system tenant: only a platform administrator lists, reads
        // or changes one. A tenant never touches a secret manager or a secret; a connection's credentials are set
        // through the connection (FDW-1086).
        Policies(AuthConstants.PlatformAdminPolicy);
        Summary(s =>
        {
            s.Summary = "Get secret manager";
            s.Description = "Returns detail information for a specific secret manager configuration.";
        });
        ConfigureEndpoint();
    }

    /// <summary>Override to add Tags or other endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint() { }

    /// <inheritdoc/>
    public override async Task HandleAsync(GetSecretManagerRequest req, CancellationToken ct)
    {
        SecretManagerEndpointLog<GetSecretManagerEndpointBase>.GettingSecretManager(_logger, req.Name);

        // The platform's own managers are rows of the system tenant, which only the system context reads (FDW-9246): a platform administrator reads them in the
        // platform's scope, every other caller in its own session under the tenant row policy (PlatformAdministratorScope, the reservation's own test).
        // The scope holds for the read of the manager and of its description, and ends with the route.
        using var platform = PlatformAdministratorScope.Enter(
            "GET /secret-managers/{Name}", User, Resolve<ISystemRoleConfiguration>(), Resolve<IAuthenticationContextAccessor>(), _logger);

        var getResult = await _configProvider.Get(req.Name, ct).ConfigureAwait(false);
        // A read that failed or was cancelled is answered as itself, never as "not found" (FDW-10707).
        if (!getResult.HasSucceeded(out var config))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(getResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (config == null)
        {
            SecretManagerEndpointLog<GetSecretManagerEndpointBase>.SecretManagerNotFound(_logger, req.Name);
            await HttpContext.WriteNotFound("SecretManager", req.Name, ct).ConfigureAwait(false);
            return;
        }

        // SecretManagerType IS the implementation the domain row names. Description and
        // Environment are columns on the sec.SecretManager domain row, which a domain read does
        // not carry, so they are the app's to fill -- second-wave-split payload, not invented here.
        var option = SecretManagerTypes.ByName(config.Implementation);
        if (ReferenceEquals(option, SecretManagerTypes.NotFound))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                Failure.From(SecretManagerEndpointLog<GetSecretManagerEndpointBase>.SecretManagerTypeUnknown(
                    _logger, config.Implementation, string.Join(", ", SecretManagerTypes.All().Select(known => known.Value.Name)))),
                HttpContext)).ConfigureAwait(false);
            return;
        }

        var shown = SecretManagerSettings.Shown(option, config, _logger);
        if (!shown.HasSucceeded(out var shownValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(shown, HttpContext)).ConfigureAwait(false);
            return;
        }

        // The secret manager domain never fills a record on load (FDW-6208): a description the settings show is read here, once for this answer, and a failed read fails the route.
        var described = await SecretManagerDescriptions.Fill(shownValue!, config, _descriptions, ct).ConfigureAwait(false);
        if (!described.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(described, HttpContext)).ConfigureAwait(false);
            return;
        }

        var detail = new SecretManagerDetailResponse
        {
            Id = config.Id,
            Name = config.Name,
            SecretManagerType = config.Implementation,
            Implementation = config.Implementation,
            Configuration = shownValue
        };

        await Send.OkAsync(detail, ct).ConfigureAwait(false);
    }
}

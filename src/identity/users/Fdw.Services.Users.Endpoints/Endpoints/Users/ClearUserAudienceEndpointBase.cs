using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Users.Endpoints;

/// <summary>Clear the tenant a user serves (FDW-8366). A platform administrator may, and when the host says so a tenant's administrator for its own tenant (FDW-8386); each change is recorded in the administrative audit.</summary>
public abstract class ClearUserAudienceEndpointBase : Endpoint<UserScopedRequest>
{
    private readonly IUserConfigurationProvider _users;
    private readonly ILogger<ClearUserAudienceEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="ClearUserAudienceEndpointBase"/> class.</summary>
    /// <param name="users">The users.</param>
    /// <param name="logger">The logger.</param>
    protected ClearUserAudienceEndpointBase(IUserConfigurationProvider users, ILogger<ClearUserAudienceEndpointBase> logger)
    {
        _users = users;
        _logger = logger;
    }

    /// <summary>Gets the permission the route needs, beside being an administrator who may change the audience.</summary>
    protected virtual string WritePolicy => "users:write";

    /// <inheritdoc/>
    public override void Configure()
    {
        Delete("/users/{IdOrName}/audience");
        Policies(WritePolicy);
        Summary(s =>
        {
            s.Summary = "Clear the tenant a user serves";
            s.Description = "Clears the user's audience, so its credentials carry none. A key follows a change within each host's cache poll (CacheChangePollIntervalSeconds, 10 seconds unless the host states another). Each change ends the tokens and sessions the user already has, so they sign in again. Answers 409, and changes nothing, when the user was changed at the same time: send it again. Platform administrators, and when the host says so a tenant's administrator for its own tenant and the users homed in it.";
        });
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (tags).</summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(UserScopedRequest req, CancellationToken ct)
    {
        var changed = await Change(req, ct).ConfigureAwait(false);
        if (!changed.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(changed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Change(UserScopedRequest req, CancellationToken ct)
    {
        var roles = Resolve<ISystemRoleConfiguration>();
        var admitted = UserAudienceChange.Admit(roles, Resolve<UserAudiencePolicy>(), User, req.IdOrName, _logger);
        if (!admitted.IsSuccess)
            return admitted;

        var permitted = await UserAudienceChange.Permitted(_users, roles, User, req.IdOrName, null, _logger, ct).ConfigureAwait(false);
        if (!permitted.HasSucceeded(out var permittedValue) || permittedValue is not { } user)
            return permitted.PassUp();

        return await UserAudienceChange.Apply(
            _users, Resolve<ITokenRevocationStore>(), Resolve<IAdministrativeAudit>(), roles, User, user.Id, req.IdOrName, null, _logger, ct)
            .ConfigureAwait(false);
    }
}

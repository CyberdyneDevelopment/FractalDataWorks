using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.MessageLogging;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Generic base endpoint for updating a user.
/// </summary>
/// <typeparam name="TRequest">The request type, host-extensible beyond <see cref="UpdateUserRequest"/>.</typeparam>
public abstract class UpdateUserEndpointBase<TRequest> : Endpoint<TRequest>
    where TRequest : UpdateUserRequest
{
    /// <summary>Initializes a new instance of the <see cref="UpdateUserEndpointBase{TRequest}"/> class.</summary>
        private readonly IUserConfigurationProvider _userProvider;

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="UpdateUserEndpointBase{TRequest}"/> class.</summary>
    protected UpdateUserEndpointBase(ILogger logger, IUserConfigurationProvider userProvider)
    {
        EndpointLogger = logger;
        _userProvider = userProvider;
    }


    /// <summary>
    /// Gets the user provider.
    /// </summary>
    protected IUserConfigurationProvider UserProvider => _userProvider;

    /// <summary>
    /// Gets the RBAC policy required by this endpoint. Defaults to "users:write".
    /// </summary>
    protected virtual string WritePolicy => "users:write";

    /// <inheritdoc />
    public override void Configure()
    {
        // FDW-1047: route param is {IdOrName}, like every other /users/{...} route. One template has one parameter name,
        // or the reference document lists two paths that OpenAPI cannot tell apart.
        Patch("/users/{IdOrName}");
        Policies(WritePolicy);
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override to configure endpoint-specific settings (auth, summary, etc.).
    /// </summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(TRequest req, CancellationToken ct)
    {
        var result = req.IsActive == false
            ? await Disable(req, ct).ConfigureAwait(false)
            : await Update(req, ct).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }

    private ILogger<UpdateUserEndpointBase<TRequest>> OwnLogger => EndpointLogger.ForOwner<UpdateUserEndpointBase<TRequest>>();

    // Disabling ends the sign-ins the user has. It does so on every such request, so one sent again after a failure ends them then (FDW-8406).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Disable(TRequest req, CancellationToken ct)
    {
        if (TryResolve<ITokenRevocationStore>() is not { } revocations)
            return Failure.From(UserEndpointLog<UpdateUserEndpointBase<TRequest>>.UserSignInServicesMissing(OwnLogger, req.IdOrName));

        // Read before the change, which may rename the user.
        var found = await UserRouteTarget.Resolve(_userProvider, User, req.IdOrName, EndpointLogger, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var user))
            return found.PassUp();

        if (user is null)
            return Failure.From(UserEndpointLog<UpdateUserEndpointBase<TRequest>>.UpdateUserNotFound(OwnLogger, req.IdOrName));

        var wasActive = user.IsActive;
        var updated = await Update(req, ct).ConfigureAwait(false);
        if (!updated.IsSuccess)
            return updated;

        var ended = await UserSignIns.End(revocations, user.Id, req.IdOrName, OwnLogger, ct).ConfigureAwait(false);
        return await UserSignIns.Record(
            TryResolve<IAdministrativeAudit>(), ended, "UserDisabled", user.Id, req.IdOrName, wasActive.ToString(), bool.FalseString, OwnLogger).ConfigureAwait(false);
    }

    /// <summary>
    /// Performs the update operation. Implementers must provide update logic.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result> Update(TRequest request, CancellationToken ct);
}

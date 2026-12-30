using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Generic base endpoint for deleting a user.
/// </summary>
public abstract class DeleteUserEndpointBase : Endpoint<UserScopedRequest>
{
    /// <summary>Initializes a new instance of the <see cref="DeleteUserEndpointBase"/> class.</summary>
        private readonly IUserConfigurationProvider _userProvider;

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<DeleteUserEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="DeleteUserEndpointBase"/> class.</summary>
    protected DeleteUserEndpointBase(ILogger<DeleteUserEndpointBase> logger, IUserConfigurationProvider userProvider)
    {
        EndpointLogger = logger;
        _userProvider = userProvider;
    }


    /// <summary>
    /// Gets the user provider.
    /// </summary>
    protected IUserConfigurationProvider UserProvider => _userProvider;

    /// <summary>
    /// Gets the RBAC policy required by this endpoint. Defaults to "users:delete".
    /// </summary>
    protected virtual string DeletePolicy => "users:delete";

    /// <inheritdoc />
    public override void Configure()
    {
        // API-66: route param is {IdOrName} — accepts either Guid id or username.
        Delete("/users/{IdOrName}");
        Policies(DeletePolicy);
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override to configure endpoint-specific settings (auth, summary, etc.).
    /// </summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(UserScopedRequest req, CancellationToken ct)
    {
        
        // A failed read is answered with its own code; only a user that is not there answers DeleteUserUserNotFound (FDW-8952).
        var lookup = (Guid.TryParse(req.IdOrName, out var requestedId)
            ? await _userProvider.Get(requestedId, ct).ConfigureAwait(false)
            : await _userProvider.Get(req.IdOrName, ct).ConfigureAwait(false)).WhenAbsent(
                () => Failure.From(UserEndpointLog<DeleteUserEndpointBase>.DeleteUserUserNotFound(EndpointLogger, req.IdOrName)));
        if (!lookup.HasSucceeded(out var lookupValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(lookup, HttpContext)).ConfigureAwait(false);
            return;
        }

        var result = await DeleteAndEndSignIns(lookupValue!.Id, req.IdOrName, ct).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }

    // A deleted user cannot be read, so a delete sent again cannot end their sign-ins. They are ended before the delete, where a failure
    // changes nothing and can be sent again, and once more after it, for any made in between (FDW-8406).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> DeleteAndEndSignIns(Guid userId, string idOrName, CancellationToken ct)
    {
        if (TryResolve<ITokenRevocationStore>() is not { } revocations)
            return Failure.From(UserEndpointLog<DeleteUserEndpointBase>.UserSignInServicesMissing(EndpointLogger, idOrName));

        var before = await revocations.RevokeAll(userId, DateTimeOffset.UtcNow, ct).ConfigureAwait(false);
        if (!before.IsSuccess)
            return before.Caused(UserEndpointLog<DeleteUserEndpointBase>.UserNotDeletedSignInsNotEnded(EndpointLogger, idOrName, before.CurrentMessage));

        OnDeletingUser(userId);

        var deleted = await _userProvider.Delete(userId, ct).ConfigureAwait(false);
        if (!deleted.IsSuccess)
            return deleted;

        OnUserDeleted(userId);

        var after = await revocations.RevokeAll(userId, DateTimeOffset.UtcNow, ct).ConfigureAwait(false);
        return await UserSignIns.Record(
            TryResolve<IAdministrativeAudit>(),
            after.IsSuccess ? after : after.Caused(UserEndpointLog<DeleteUserEndpointBase>.DeletedUserLateSignInsNotEnded(EndpointLogger, idOrName, after.CurrentMessage)),
            "UserDeleted", userId, idOrName, null, null, EndpointLogger).ConfigureAwait(false);
    }

    /// <summary>
    /// Called when deleting a user. Override for custom logging.
    /// </summary>
    protected virtual void OnDeletingUser(Guid userId)
    {
    }

    /// <summary>
    /// Called when a user has been deleted. Override for custom logging.
    /// </summary>
    protected virtual void OnUserDeleted(Guid userId)
    {
    }
}

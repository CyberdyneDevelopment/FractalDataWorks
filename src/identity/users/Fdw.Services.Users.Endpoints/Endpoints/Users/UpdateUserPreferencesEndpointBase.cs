using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Users;
using Fdw.Services.Users.Models;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Abstract base class for updating user preferences (PATCH /users/me/preferences).
/// </summary>
public abstract class UpdateUserPreferencesEndpointBase : Endpoint<UpdateUserPreferencesRequest>
{
    private readonly IUserPreferenceConfigurationProvider _preferenceProvider;
    private readonly ILogger<UpdateUserPreferencesEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateUserPreferencesEndpointBase"/> class.
    /// </summary>
    /// <param name="preferenceProvider">The user preference configuration provider.</param>
    /// <param name="logger">The logger.</param>
    protected UpdateUserPreferencesEndpointBase(
        IUserPreferenceConfigurationProvider preferenceProvider,
        ILogger<UpdateUserPreferencesEndpointBase> logger)
    {
        _preferenceProvider = preferenceProvider;
        _logger = logger;
    }

    /// <summary>
    /// Gets the user preference configuration provider.
    /// </summary>
    protected IUserPreferenceConfigurationProvider PreferenceProvider => _preferenceProvider;

    /// <summary>
    /// Gets the logger.
    /// </summary>
    protected ILogger EndpointLogger => _logger;

    /// <inheritdoc/>
    public override void Configure()
    {
        Patch("/users/me/preferences");
        Summary(s =>
        {
            s.Summary = "Update user preferences";
            s.Description = "Sets or updates preferences for the current user.";
        });
        ConfigureEndpoint();
    }

    /// <summary>
    /// Additional endpoint-specific configuration. Override for custom setup.
    /// </summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(UpdateUserPreferencesRequest req, CancellationToken ct)
    {
        if (!PreferenceEndpointIdentity.TryGetUserId(User, out var userId))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<UpdateUserPreferencesEndpointBase>.UpdateUserPreferencesNotSignedIn(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        try
        {
            // A user's preferences are found by the name the row was written under -- the user's id.
            var loadResult = await _preferenceProvider.Get(PreferenceEndpointIdentity.RowName(userId), ct).ConfigureAwait(false);
            if (!loadResult.HasSucceeded(out var load))
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(loadResult, HttpContext)).ConfigureAwait(false);
                return;
            }

            var existing = load;
            var record = existing is not null
                ? existing
                : new UserPreferencesImplementationConfiguration
                {
                    Id = Guid.CreateVersion7(),
                    Name = PreferenceEndpointIdentity.RowName(userId),
                    UserId = userId,
                    IsCurrent = true,
                    IsDeleted = false,
                };

            var applied = UserPreferenceChanges.Apply(req, record, _logger);
            if (!applied.IsSuccess)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(applied, HttpContext)).ConfigureAwait(false);
                return;
            }

            var saveResult = await _preferenceProvider
                .Save(record, "UserPreferences", "UserPreferences", PreferenceEndpointIdentity.RowName(userId), ct)
                .ConfigureAwait(false);
            if (!saveResult.IsSuccess)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(saveResult, HttpContext)).ConfigureAwait(false);
                return;
            }

            await Send.NoContentAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            UserEndpointLog<UpdateUserPreferencesEndpointBase>.UpdatePreferencesFailed(_logger, ex, userId.ToString());
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<UpdateUserPreferencesEndpointBase>.UpdateUserPreferencesFaulted(_logger)), HttpContext)).ConfigureAwait(false);
        }
    }
}

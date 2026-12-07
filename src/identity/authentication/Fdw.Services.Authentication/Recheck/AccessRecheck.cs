using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Authentication.Abstractions.Recheck;
using Fdw.Services.Authentication.Abstractions.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Logging;
using Fdw.Services.Settings;
using Fdw.Services.TokenManagers.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authentication.Recheck;

/// <summary>
/// The framework's comparison of a credential with its holder's ended sign-ins (FDW-8503): the setting says whether it is made, and the
/// revocation store whether the sign-ins were ended since the credential's access was read.
/// </summary>
/// <remarks>
/// The setting is read as the system principal, because it is asked before a sign-in's caller is a principal. A server setting row that is
/// active states the value; where there is none, and where the host registers no settings domain and so can state none, the value
/// <see cref="AccessRecheckOption"/> declares or a host overrides applies. A setting that cannot be read is that read's failure, never the
/// declared value.
/// </remarks>
public sealed class AccessRecheck : IAccessRecheck
{
    private readonly ITokenRevocationStore _revocations;
    private readonly IAuthenticationContextAccessor _authContextAccessor;
    private readonly IServerSettingConfigurationProvider? _settings;
    private readonly ILogger<AccessRecheck> _logger;

    /// <summary>Initializes a new instance of the <see cref="AccessRecheck"/> class.</summary>
    /// <param name="revocations">Answers whether a user's sign-ins were ended since a moment.</param>
    /// <param name="authContextAccessor">Lets the setting be read as the system principal.</param>
    /// <param name="settings">The server settings; null in a host that registers no settings domain.</param>
    /// <param name="logger">The logger.</param>
    public AccessRecheck(
        ITokenRevocationStore revocations,
        IAuthenticationContextAccessor authContextAccessor,
        IServerSettingConfigurationProvider? settings = null,
        ILogger<AccessRecheck>? logger = null)
    {
        _revocations = revocations;
        _authContextAccessor = authContextAccessor;
        _settings = settings;
        _logger = logger ?? NullLogger<AccessRecheck>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Confirm(Guid userId, DateTimeOffset? accessReadAt, CancellationToken cancellationToken = default)
    {
        var on = await IsOn(cancellationToken).ConfigureAwait(false);
        if (on.IsFailure)
            return on;

        if (!on.Value)
        {
            AccessRecheckLog.SwitchedOff(_logger, userId);
            return GenericResult.Success();
        }

        if (accessReadAt is not { } readAt)
            return Overtaken(AccessRecheckLog.ReadMomentNotRecorded(_logger, userId));

        var ended = await _revocations.EndedSince(userId, readAt, cancellationToken).ConfigureAwait(false);
        if (ended.IsFailure)
            return ended;

        if (ended.Value)
            return Overtaken(AccessRecheckLog.SignInsEndedSinceTheRead(_logger, userId, readAt));

        AccessRecheckLog.Unchanged(_logger, userId, readAt);
        return GenericResult.Success();
    }

    private IGenericResult Overtaken(Fdw.Messages.IGenericMessage why)
        => GenericResult.Chain(AuthenticationResultCodes.ByName("SignInOvertaken"), GenericResult.Failure(why), _logger);

    private async Task<IGenericResult<bool>> IsOn(CancellationToken cancellationToken)
    {
        if (_settings is not null)
        {
            using var scope = new SystemAuthenticationContextScope(_authContextAccessor);

            var read = await _settings.Get(AccessRecheckOption.RecheckAccessAfterIssue, cancellationToken).ConfigureAwait(false);
            if (read.IsFailure)
                return read.ToNewResult<bool>();

            if (read.Value is { IsActive: true } row)
            {
                return bool.TryParse(row.SettingValue, out var stated)
                    ? GenericResult<bool>.Success(stated)
                    : GenericResult<bool>.Failure(AccessRecheckLog.SettingUnreadable(_logger, row.SettingValue));
            }
        }

        return ServiceTypeDefaults.TryResolve(AccessRecheckOption.Instance, AccessRecheckOption.RecheckAccessAfterIssue, out var declared) && declared is bool answer
            ? GenericResult<bool>.Success(answer)
            : GenericResult<bool>.Failure(AccessRecheckLog.SettingNotDeclared(_logger));
    }
}

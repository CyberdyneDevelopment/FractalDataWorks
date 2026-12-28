using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Security.Hashing;
using Fdw.Services.Credentials.Abstractions;
using Fdw.Services.Credentials.Abstractions.Outcomes;
using Fdw.Services.Users.Abstractions;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Fdw.Services.Users.Services;

/// <summary>
/// The credential EDGE. Hashes the plaintext on arrival (KDF with the user's salt), discards the
/// plaintext, hands the derived hash to the password <see cref="ICredentialService"/> (which peppers +
/// compares inside the vault), then composes the caller-facing <see cref="ICredentialOutcome"/> from
/// non-secret policy metadata (lockout counter, password age, must-change flag).
/// </summary>
/// <remarks>
/// Plaintext never reaches the vault and is never stored or logged. The vault produces only
/// Match/NoMatch; expiry, must-change, and lockout are composed HERE from non-secret data on the user
/// record (README §5/§6/§7). The negative path runs the same KDF against a fixed decoy salt so timing
/// does not enumerate accounts, and every failure logs a single uniform "denied" message.
/// Reads and writes of usr.Users security columns now go through <see cref="IUserConfigurationProvider"/>
/// instead of directly against the configuration gateway.
/// </remarks>
public sealed class UserCredentialService : IUserCredentialService
{
    private const string PasswordSecretType = "Password";

    private const string DecoySaltBase64 = "ZmR3LWRlY295LXNhbHQwMQ==";

    // The users domain's own configuration row, on the domain's own store.
    private const string ConfigurationName = "UsersService";

    private readonly ICredentialServiceProvider _credentialServiceProvider;
    private readonly UsersServiceConfigurationProvider _configuration;
    private readonly IUserConfigurationProvider _userProvider;
    private readonly IAuthenticationContextAccessor _authContextAccessor;
    private readonly ILogger<UserCredentialService> _logger;

    private ICredentialService? _credentialService;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserCredentialService"/> class.
    /// </summary>
    public UserCredentialService(
        ICredentialServiceProvider credentialServiceProvider,
        UsersServiceConfigurationProvider configuration,
        IUserConfigurationProvider userProvider,
        IAuthenticationContextAccessor authContextAccessor,
        ILogger<UserCredentialService>? logger = null)
    {
        _credentialServiceProvider = credentialServiceProvider;
        _configuration = configuration;
        _userProvider = userProvider;
        _authContextAccessor = authContextAccessor;
        _logger = logger ?? NullLogger<UserCredentialService>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult<ICredentialOutcome>> Verify(
        Guid userId, string secretType, string plaintext, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(secretType, PasswordSecretType, StringComparison.OrdinalIgnoreCase))
            return GenericResult<ICredentialOutcome>.Failure(UserLog.SecretTypeNotSupported(_logger, userId, secretType));

        // This platform authentication lookup precedes the request authentication context.
        using var systemScope = new SystemAuthenticationContextScope(_authContextAccessor);

        var configurationResult = await LoadConfiguration(cancellationToken).ConfigureAwait(false);
        if (configurationResult.IsFailure)
            return configurationResult.ToNewResult<ICredentialOutcome>();

        var policy = configurationResult.Value!;
        if (policy.MaxFailedLoginAttempts > 0 && policy.LockoutDurationMinutes <= 0)
            return GenericResult<ICredentialOutcome>.Failure(
                UserLog.PasswordPolicyInvalid(_logger, "MaxFailedLoginAttempts is set but LockoutDurationMinutes is not positive"));

        var serviceResult = await ResolveCredentialService(userId, secretType, cancellationToken).ConfigureAwait(false);
        if (!serviceResult.IsSuccess || serviceResult.Value is null)
            return serviceResult.ToNewResult<ICredentialOutcome>();

        var userCfgResult = await GetUserSecurity(userId, cancellationToken).ConfigureAwait(false);

        if (!userCfgResult.IsSuccess)
            return GenericResult.Caused(userCfgResult, UserLog.UserSecurityLookupFailed(_logger, userId)).ToNewResult<ICredentialOutcome>();

        var userCfg = userCfgResult.Value;

        if (userCfg is null || string.IsNullOrEmpty(userCfg.Salt) || string.IsNullOrWhiteSpace(userCfg.AlgorithmName))
            return RunDecoyAndDeny(userId, plaintext, policy);

        var algorithm = PasswordHashAlgorithms.ByName(userCfg.AlgorithmName);
        if (algorithm == PasswordHashAlgorithms.NotFound)
            return GenericResult<ICredentialOutcome>.Failure(
                UserLog.VaultAlgorithmNotFound(_logger, userId, secretType, userCfg.AlgorithmName));

        var derivedHash = algorithm.DeriveKey(plaintext, userCfg.Salt);

        var validate = await serviceResult.Value.Validate(userId, derivedHash, cancellationToken).ConfigureAwait(false);
        if (!validate.IsSuccess || validate.Value is null)
            return validate;

        var now = DateTimeOffset.UtcNow;

        if (!validate.Value.GrantsAccess)
            return await OnNoMatch(userId, userCfg, policy, now, cancellationToken).ConfigureAwait(false);

        return await ComposeSuccessOutcome(userId, userCfg, policy, now, cancellationToken).ConfigureAwait(false);
    }

    private IGenericResult<ICredentialOutcome> RunDecoyAndDeny(Guid userId, string plaintext, IUsersServiceImplementationConfiguration policy)
    {
        var decoyAlgorithm = PasswordHashAlgorithms.ByName(policy.PasswordHashAlgorithm);
        if (decoyAlgorithm != PasswordHashAlgorithms.NotFound)
            _ = decoyAlgorithm.DeriveKey(plaintext, DecoySaltBase64);

        UserLog.NoPasswordOnFileDecoy(_logger, userId);
        UserLog.AuthenticationDenied(_logger, userId);
        return GenericResult<ICredentialOutcome>.Success(CredentialOutcomes.ByName("NoMatch"));
    }

    private async Task<IGenericResult<ICredentialOutcome>> ComposeSuccessOutcome(
        Guid userId, IUserImplementationConfiguration userCfg, IUsersServiceImplementationConfiguration policy, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (userCfg.LockoutEnd is { } lockoutEnd && lockoutEnd > now)
        {
            UserLog.AuthenticationDenied(_logger, userId);
            return GenericResult<ICredentialOutcome>.Success(CredentialOutcomes.ByName("TooManyAttempts"));
        }

        if (userCfg.FailedLoginCount != 0 || userCfg.LockoutEnd is not null)
            await ResetLockout(userId, userCfg, cancellationToken).ConfigureAwait(false);

        if (policy.PasswordMaxAgeDays > 0
            && userCfg.LastPasswordChangedAt is { } changedAt
            && changedAt.AddDays(policy.PasswordMaxAgeDays) < now)
        {
            UserLog.CredentialOutcomeComposed(_logger, userId, "Expired");
            return GenericResult<ICredentialOutcome>.Success(CredentialOutcomes.ByName("Expired"));
        }

        if (userCfg.MustChangePasswordOnLogin)
        {
            UserLog.CredentialOutcomeComposed(_logger, userId, "MustChange");
            return GenericResult<ICredentialOutcome>.Success(CredentialOutcomes.ByName("MustChange"));
        }

        UserLog.CredentialOutcomeComposed(_logger, userId, "Match");
        return GenericResult<ICredentialOutcome>.Success(CredentialOutcomes.ByName("Match"));
    }

    private async Task<IGenericResult<ICredentialOutcome>> OnNoMatch(
        Guid userId, IUserImplementationConfiguration userCfg, IUsersServiceImplementationConfiguration policy, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Counted on the stored user, so wrong passwords that overlap each count (FDW-8366).
        var locked = false;
        var write = await _userProvider.Change(
            userId,
            user =>
            {
                user.FailedLoginCount++;
                locked = LocksOut(user.FailedLoginCount, policy);
                if (locked)
                    user.LockoutEnd = now.AddMinutes(policy.LockoutDurationMinutes);

                return GenericResult.Success();
            },
            cancellationToken).ConfigureAwait(false);
        if (write.IsFailure)
        {
            // The attempt is not stored, and the sign-in is still answered, from the user it read.
            UserLog.LockoutCounterUpdateFailed(_logger, userId, write.FailureReason().Message);
            locked = LocksOut(userCfg.FailedLoginCount + 1, policy);
        }

        if (locked)
            UserLog.AccountLockedOut(_logger, userId);

        UserLog.AuthenticationDenied(_logger, userId);
        return GenericResult<ICredentialOutcome>.Success(CredentialOutcomes.ByName(locked ? "TooManyAttempts" : "NoMatch"));
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Store(
        Guid userId, string secretType, string plaintext, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(secretType, PasswordSecretType, StringComparison.OrdinalIgnoreCase))
            return GenericResult.Failure(UserLog.SecretTypeNotSupported(_logger, userId, secretType));

        var serviceResult = await ResolveCredentialService(userId, secretType, cancellationToken).ConfigureAwait(false);
        if (!serviceResult.IsSuccess || serviceResult.Value is null)
            return serviceResult;

        var configurationResult = await LoadConfiguration(cancellationToken).ConfigureAwait(false);
        if (configurationResult.IsFailure)
            return configurationResult;

        var algorithm = PasswordHashAlgorithms.ByName(configurationResult.Value!.PasswordHashAlgorithm);
        if (algorithm == PasswordHashAlgorithms.NotFound)
            return GenericResult.Failure(
                UserLog.VaultAlgorithmNotFound(_logger, userId, secretType, configurationResult.Value!.PasswordHashAlgorithm));

        var hashResult = algorithm.HashPassword(plaintext);

        var createResult = await serviceResult.Value
            .Create(userId, Convert.FromBase64String(hashResult.Hash), cancellationToken)
            .ConfigureAwait(false);
        if (!createResult.IsSuccess)
        {
            UserLog.VaultStoreFailed(_logger, userId, secretType);
            return createResult;
        }

        // The hash is already stored, so until this succeeds the user cannot sign in with either password. A conflict here is answered, and
        // storing the password again writes both. It is not retried here (FDW-8366).
        var updateResult = await _userProvider.Change(
            userId,
            user =>
            {
                user.Salt = hashResult.Salt;
                user.AlgorithmName = hashResult.AlgorithmName;
                user.LastPasswordChangedAt = DateTimeOffset.UtcNow;
                user.MustChangePasswordOnLogin = false;
                return GenericResult.Success();
            },
            cancellationToken).ConfigureAwait(false);
        if (updateResult.IsFailure)
        {
            UserLog.VaultStoreFailed(_logger, userId, secretType);
            return updateResult;
        }

        UserLog.VaultStored(_logger, userId, secretType, hashResult.AlgorithmName);
        return GenericResult.Success();
    }

    /// <inheritdoc />
    public async Task<IGenericResult<bool>> HasCredential(
        Guid userId, string secretType, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(secretType, PasswordSecretType, StringComparison.OrdinalIgnoreCase))
            return GenericResult<bool>.Failure(UserLog.SecretTypeNotSupported(_logger, userId, secretType));

        var serviceResult = await ResolveCredentialService(userId, secretType, cancellationToken).ConfigureAwait(false);
        if (!serviceResult.IsSuccess || serviceResult.Value is null)
            return serviceResult.ToNewResult<bool>();

        return await serviceResult.Value.Exists(userId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Remove(
        Guid userId, string secretType, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(secretType, PasswordSecretType, StringComparison.OrdinalIgnoreCase))
            return GenericResult.Failure(UserLog.SecretTypeNotSupported(_logger, userId, secretType));

        var serviceResult = await ResolveCredentialService(userId, secretType, cancellationToken).ConfigureAwait(false);
        if (!serviceResult.IsSuccess || serviceResult.Value is null)
            return serviceResult;

        var disabled = await serviceResult.Value.Disable(userId, cancellationToken).ConfigureAwait(false);
        if (disabled.IsFailure)
        {
            UserCredentialLog.RemoveFailed(_logger, userId, secretType);
            return disabled;
        }

        UserCredentialLog.Removed(_logger, userId, secretType);
        return GenericResult.Success();
    }

    /// <inheritdoc />
    public async Task<IGenericResult> ForcePasswordChange(Guid userId, CancellationToken cancellationToken = default)
    {
        var result = await _userProvider.Change(
            userId,
            user =>
            {
                user.MustChangePasswordOnLogin = true;
                return GenericResult.Success();
            },
            cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            UserCredentialLog.ForceChangeFailed(_logger, userId);
            return result;
        }

        UserCredentialLog.ForceChangeSet(_logger, userId);
        return GenericResult.Success();
    }

    // Why a helper: every caller needs the row and a non-null value, and folding the two checks
    // into one keeps each call site to a single branch.
    private async Task<IGenericResult<IUsersServiceImplementationConfiguration>> LoadConfiguration(CancellationToken cancellationToken)
    {
        var result = await _configuration.Get(ConfigurationName, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
            return result;

        return result.Value is null
            ? GenericResult<IUsersServiceImplementationConfiguration>.Failure(
                UserLog.CredentialServiceNameMissing(_logger))
            : result;
    }

    private async Task<IGenericResult<ICredentialService>> ResolveCredentialService(
        Guid userId, string secretType, CancellationToken cancellationToken)
    {
        if (_credentialService is not null)
            return GenericResult<ICredentialService>.Success(_credentialService);

        var configurationResult = await LoadConfiguration(cancellationToken).ConfigureAwait(false);
        if (configurationResult.IsFailure)
            return configurationResult.ToNewResult<ICredentialService>();

        var serviceName = configurationResult.Value!.CredentialServiceName;
        if (string.IsNullOrWhiteSpace(serviceName))
            return GenericResult<ICredentialService>.Failure(UserLog.CredentialServiceNameMissing(_logger));

        var serviceResult = await _credentialServiceProvider
            .Get(new CredentialServiceRequest(null, serviceName), cancellationToken)
            .ConfigureAwait(false);

        if (serviceResult.IsFailure)
            return GenericResult.Caused(serviceResult, UserLog.CredentialServiceResolveFailed(_logger, serviceName!, userId, secretType))
                .ToNewResult<ICredentialService>();

        if (serviceResult.Value is null)
            return GenericResult<ICredentialService>.Failure(
                UserLog.CredentialServiceResolveFailed(_logger, serviceName!, userId, secretType));

        _credentialService = serviceResult.Value;
        return GenericResult<ICredentialService>.Success(_credentialService);
    }

    private Task<IGenericResult<IUserImplementationConfiguration>> GetUserSecurity(Guid userId, CancellationToken cancellationToken)
        => _userProvider.Get(userId, cancellationToken);

    private static bool LocksOut(int failedCount, IUsersServiceImplementationConfiguration policy)
        => policy.MaxFailedLoginAttempts > 0 && failedCount >= policy.MaxFailedLoginAttempts;

    // Clears only the count and the lockout this sign-in saw. A newer one came from attempts it knows nothing of, so it stays (FDW-8366).
    private async Task ResetLockout(Guid userId, IUserImplementationConfiguration seen, CancellationToken cancellationToken)
    {
        var newer = false;
        var write = await _userProvider.Change(
            userId,
            user =>
            {
                newer = user.FailedLoginCount != seen.FailedLoginCount || user.LockoutEnd != seen.LockoutEnd;
                if (newer)
                    return GenericResult.Failure(UserLog.LockoutNewerThanSignIn(_logger, userId));

                user.FailedLoginCount = 0;
                user.LockoutEnd = null;
                return GenericResult.Success();
            },
            cancellationToken).ConfigureAwait(false);
        if (write.IsFailure && !newer)
            UserLog.LockoutCounterUpdateFailed(_logger, userId, write.FailureReason().Message);
    }
}

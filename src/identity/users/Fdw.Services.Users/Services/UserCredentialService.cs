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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ICredentialOutcome>> Verify(
        Guid userId, string secretType, string plaintext, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(secretType, PasswordSecretType, StringComparison.OrdinalIgnoreCase))
            return Failure.From(UserLog<UserCredentialService>.SecretTypeNotSupported(_logger, userId, secretType));

        // This platform authentication lookup precedes the request authentication context.
        using var systemScope = new SystemAuthenticationContextScope(_authContextAccessor);

        var configurationResult = await LoadConfiguration(cancellationToken).ConfigureAwait(false);
        if (!configurationResult.HasSucceeded(out var configuration))
            return configurationResult.PassUp<ICredentialOutcome>();

        var policy = configuration!;
        if (policy.MaxFailedLoginAttempts > 0 && policy.LockoutDurationMinutes <= 0)
            return Failure.From(UserLog<UserCredentialService>.PasswordPolicyInvalid(_logger, "MaxFailedLoginAttempts is set but LockoutDurationMinutes is not positive"));

        var serviceResult = await ResolveCredentialService(userId, secretType, cancellationToken).ConfigureAwait(false);
        if (!serviceResult.HasSucceeded(out var service) || service is null)
            return serviceResult.PassUp<ICredentialOutcome>();

        var userCfgResult = await GetUserSecurity(userId, cancellationToken).ConfigureAwait(false);

        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (userCfgResult.IsCancelled)
            return userCfgResult.PassUp<ICredentialOutcome>();

        if (!userCfgResult.HasSucceeded(out var userCfgResultValue))
            return userCfgResult.Caused(UserLog<UserCredentialService>.UserSecurityLookupFailed(_logger, userId)).PassUp<ICredentialOutcome>();

        var userCfg = userCfgResultValue;

        if (userCfg is null || string.IsNullOrEmpty(userCfg.Salt) || string.IsNullOrWhiteSpace(userCfg.AlgorithmName))
            return RunDecoyAndDeny(userId, plaintext, policy);

        var algorithm = PasswordHashAlgorithms.ByName(userCfg.AlgorithmName);
        if (algorithm == PasswordHashAlgorithms.NotFound)
            return Failure.From(UserLog<UserCredentialService>.VaultAlgorithmNotFound(_logger, userId, secretType, userCfg.AlgorithmName));

        var derivedHash = algorithm.DeriveKey(plaintext, userCfg.Salt);

        return await Decide(userId, service, derivedHash, userCfg, policy, cancellationToken).ConfigureAwait(false);
    }

    // The credential service compares the derived hash with the stored one, and its answer decides the outcome.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ICredentialOutcome>> Decide(
        Guid userId, ICredentialService service, byte[] derivedHash, IUserImplementationConfiguration userCfg,
        IUsersServiceImplementationConfiguration policy, CancellationToken cancellationToken)
    {
        var validate = await service.Validate(userId, derivedHash, cancellationToken).ConfigureAwait(false);
        if (!validate.HasSucceeded(out var validateValue) || validateValue is null)
            return validate;

        var now = DateTimeOffset.UtcNow;

        if (!validateValue.GrantsAccess)
            return await OnNoMatch(userId, userCfg, policy, now, cancellationToken).ConfigureAwait(false);

        return await ComposeSuccessOutcome(userId, userCfg, policy, now, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodes]
    private Result<ICredentialOutcome> RunDecoyAndDeny(Guid userId, string plaintext, IUsersServiceImplementationConfiguration policy)
    {
        var decoyAlgorithm = PasswordHashAlgorithms.ByName(policy.PasswordHashAlgorithm);
        if (decoyAlgorithm != PasswordHashAlgorithms.NotFound)
            _ = decoyAlgorithm.DeriveKey(plaintext, DecoySaltBase64);

        UserLog<UserCredentialService>.NoPasswordOnFileDecoy(_logger, userId);
        UserLog<UserCredentialService>.AuthenticationDenied(_logger, userId);
        return Result<ICredentialOutcome>.Succeeded(CredentialOutcomes.ByName("NoMatch"));
    }

    [ReturnsResultCodes]
    private async Task<Result<ICredentialOutcome>> ComposeSuccessOutcome(
        Guid userId, IUserImplementationConfiguration userCfg, IUsersServiceImplementationConfiguration policy, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (userCfg.LockoutEnd is { } lockoutEnd && lockoutEnd > now)
        {
            UserLog<UserCredentialService>.AuthenticationDenied(_logger, userId);
            return Result<ICredentialOutcome>.Succeeded(CredentialOutcomes.ByName("TooManyAttempts"));
        }

        if (userCfg.FailedLoginCount != 0 || userCfg.LockoutEnd is not null)
            await ResetLockout(userId, userCfg, cancellationToken).ConfigureAwait(false);

        if (policy.PasswordMaxAgeDays > 0
            && userCfg.LastPasswordChangedAt is { } changedAt
            && changedAt.AddDays(policy.PasswordMaxAgeDays) < now)
        {
            UserLog<UserCredentialService>.CredentialOutcomeComposed(_logger, userId, "Expired");
            return Result<ICredentialOutcome>.Succeeded(CredentialOutcomes.ByName("Expired"));
        }

        if (userCfg.MustChangePasswordOnLogin)
        {
            UserLog<UserCredentialService>.CredentialOutcomeComposed(_logger, userId, "MustChange");
            return Result<ICredentialOutcome>.Succeeded(CredentialOutcomes.ByName("MustChange"));
        }

        UserLog<UserCredentialService>.CredentialOutcomeComposed(_logger, userId, "Match");
        return Result<ICredentialOutcome>.Succeeded(CredentialOutcomes.ByName("Match"));
    }

    [ReturnsResultCodes]
    private async Task<Result<ICredentialOutcome>> OnNoMatch(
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

                return Result.Succeeded();
            },
            cancellationToken).ConfigureAwait(false);
        if (!write.HasSucceeded(out _))
        {
            // The attempt is not stored, and the sign-in is still answered, from the user it read.
            write.LogAndEnd(reason => UserLog<UserCredentialService>.LockoutCounterUpdateFailed(_logger, userId, reason.Message));
            locked = LocksOut(userCfg.FailedLoginCount + 1, policy);
        }

        if (locked)
            UserLog<UserCredentialService>.AccountLockedOut(_logger, userId);

        UserLog<UserCredentialService>.AuthenticationDenied(_logger, userId);
        return Result<ICredentialOutcome>.Succeeded(CredentialOutcomes.ByName(locked ? "TooManyAttempts" : "NoMatch"));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Store(
        Guid userId, string secretType, string plaintext, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(secretType, PasswordSecretType, StringComparison.OrdinalIgnoreCase))
            return Failure.From(UserLog<UserCredentialService>.SecretTypeNotSupported(_logger, userId, secretType));

        var serviceResult = await ResolveCredentialService(userId, secretType, cancellationToken).ConfigureAwait(false);
        if (!serviceResult.HasSucceeded(out var service) || service is null)
            return serviceResult.PassUp();

        var configurationResult = await LoadConfiguration(cancellationToken).ConfigureAwait(false);
        if (!configurationResult.HasSucceeded(out var configuration))
            return configurationResult.PassUp();

        var algorithm = PasswordHashAlgorithms.ByName(configuration!.PasswordHashAlgorithm);
        if (algorithm == PasswordHashAlgorithms.NotFound)
            return Failure.From(UserLog<UserCredentialService>.VaultAlgorithmNotFound(_logger, userId, secretType, configuration!.PasswordHashAlgorithm));

        var hashResult = algorithm.HashPassword(plaintext);

        var createResult = await service
            .Create(userId, Convert.FromBase64String(hashResult.Hash), cancellationToken)
            .ConfigureAwait(false);
        if (createResult.IsCancelled) return createResult;

        if (!createResult.IsSuccess)
        {
            UserLog<UserCredentialService>.VaultStoreFailed(_logger, userId, secretType);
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
                return Result.Succeeded();
            },
            cancellationToken).ConfigureAwait(false);
        if (updateResult.IsCancelled) return updateResult.WithoutValue();

        if (!updateResult.HasSucceeded(out _))
        {
            UserLog<UserCredentialService>.VaultStoreFailed(_logger, userId, secretType);
            return updateResult.PassUp();
        }

        UserLog<UserCredentialService>.VaultStored(_logger, userId, secretType, hashResult.AlgorithmName);
        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> HasCredential(
        Guid userId, string secretType, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(secretType, PasswordSecretType, StringComparison.OrdinalIgnoreCase))
            return Failure.From(UserLog<UserCredentialService>.SecretTypeNotSupported(_logger, userId, secretType));

        var serviceResult = await ResolveCredentialService(userId, secretType, cancellationToken).ConfigureAwait(false);
        if (!serviceResult.HasSucceeded(out var service) || service is null)
            return serviceResult.PassUp<bool>();

        return await service.Exists(userId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Remove(
        Guid userId, string secretType, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(secretType, PasswordSecretType, StringComparison.OrdinalIgnoreCase))
            return Failure.From(UserLog<UserCredentialService>.SecretTypeNotSupported(_logger, userId, secretType));

        var serviceResult = await ResolveCredentialService(userId, secretType, cancellationToken).ConfigureAwait(false);
        if (!serviceResult.HasSucceeded(out var service) || service is null)
            return serviceResult.PassUp();

        var disabled = await service.Disable(userId, cancellationToken).ConfigureAwait(false);
        if (disabled.IsCancelled) return disabled;

        if (!disabled.IsSuccess)
        {
            UserCredentialLog<UserCredentialService>.RemoveFailed(_logger, userId, secretType);
            return disabled;
        }

        UserCredentialLog<UserCredentialService>.Removed(_logger, userId, secretType);
        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> ForcePasswordChange(Guid userId, CancellationToken cancellationToken = default)
    {
        var result = await _userProvider.Change(
            userId,
            user =>
            {
                user.MustChangePasswordOnLogin = true;
                return Result.Succeeded();
            },
            cancellationToken).ConfigureAwait(false);
        if (result.IsCancelled) return result.WithoutValue();

        if (!result.HasSucceeded(out _))
        {
            UserCredentialLog<UserCredentialService>.ForceChangeFailed(_logger, userId);
            return result.PassUp();
        }

        UserCredentialLog<UserCredentialService>.ForceChangeSet(_logger, userId);
        return Result.Succeeded();
    }

    // Why a helper: every caller needs the row and a non-null value, and folding the two checks
    // into one keeps each call site to a single branch.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IUsersServiceImplementationConfiguration>> LoadConfiguration(CancellationToken cancellationToken)
    {
        var result = await _configuration.Get(ConfigurationName, cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue))
            return result;

        return resultValue is null
            ? Failure.From(UserLog<UserCredentialService>.CredentialServiceNameMissing(_logger))
            : result;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ICredentialService>> ResolveCredentialService(
        Guid userId, string secretType, CancellationToken cancellationToken)
    {
        if (_credentialService is not null)
            return Result<ICredentialService>.Succeeded(_credentialService);

        var configurationResult = await LoadConfiguration(cancellationToken).ConfigureAwait(false);
        if (!configurationResult.HasSucceeded(out var configuration))
            return configurationResult.PassUp<ICredentialService>();

        var serviceName = configuration!.CredentialServiceName;
        if (string.IsNullOrWhiteSpace(serviceName))
            return Failure.From(UserLog<UserCredentialService>.CredentialServiceNameMissing(_logger));

        var serviceResult = await _credentialServiceProvider
            .Get(new CredentialServiceRequest(null, serviceName), cancellationToken)
            .ConfigureAwait(false);

        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (serviceResult.IsCancelled)
            return serviceResult.PassUp<ICredentialService>();

        if (!serviceResult.HasSucceeded(out var service) || service is null)
            return serviceResult.Caused(UserLog<UserCredentialService>.CredentialServiceResolveFailed(_logger, serviceName!, userId, secretType)).PassUp<ICredentialService>();

        _credentialService = service;
        return Result<ICredentialService>.Succeeded(_credentialService);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<IUserImplementationConfiguration>> GetUserSecurity(Guid userId, CancellationToken cancellationToken)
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
                    return Failure.From(UserLog<UserCredentialService>.LockoutNewerThanSignIn(_logger, userId));

                user.FailedLoginCount = 0;
                user.LockoutEnd = null;
                return Result.Succeeded();
            },
            cancellationToken).ConfigureAwait(false);
        // The password is proved, so the sign-in goes on. A write left alone for a newer count is no failure and has its own log line.
        if (!newer)
            write.LogAndEnd(reason => UserLog<UserCredentialService>.LockoutCounterUpdateFailed(_logger, userId, reason.Message));
    }
}

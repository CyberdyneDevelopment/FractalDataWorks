using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Data;
using Fdw.Results;
using Fdw.Security.Encryption;
using Fdw.Services.Authentication.Abstractions.Execution;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Flow;
using Fdw.Services.Authentication.Logging;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authentication.Execution;

/// <summary>
/// Persists suspended flows in <c>auth.AuthenticationExecution</c>/<c>auth.ConsumedResumeToken</c>
/// (AuthDb), so a resume works regardless of which instance handles the caller's
/// return.
/// </summary>
/// <remarks>
/// <c>TryConsume</c> is one atomic <c>UPDATE ... WHERE ResumeTokenHash = @hash AND ConsumedAt IS NULL
/// AND ExpiresAt &gt; now</c> built from the narrow <see cref="AuthenticationExecutionConsumeUpdate"/>
/// shape — rows-affected is the only signal: 1 means this call won the race, 0 covers missing,
/// expired, and already-consumed identically, exactly as the table's own <c>MS_Description</c>
/// requires. The resume token itself is hashed with unkeyed SHA-256 before it ever reaches a query —
/// it already carries 256 bits of entropy, so a keyed HMAC buys nothing a plain hash doesn't.
/// </remarks>
public sealed class DatabaseExecutionStore : IAuthenticationExecutionStore
{
    private const string PathName = "auth";
    private const string ExecutionContainer = "AuthenticationExecution";
    private const string ConsumedTokenContainer = "ConsumedResumeToken";


    private readonly IConfigurationGatewayProvider _gateways;
    private readonly IAuthenticationContextAccessor _authContextAccessor;
    private readonly IEncryptionCommandExecutor _encryption;
    private readonly IAuthenticationFlowProvider _flows;
    private readonly ILogger<DatabaseExecutionStore> _logger;

    /// <summary>Initializes a new instance of the <see cref="DatabaseExecutionStore"/> class.</summary>
    /// <param name="gateways">Holds the gateway for the host-declared AuthDb connection, the only path to the authentication state (FDW-1084).</param>
    /// <param name="authContextAccessor">
    /// Lets each call run as the system principal: a suspended flow belongs to no signed-in user yet,
    /// and AuthDb's container rows are invisible to an anonymous caller.
    /// </param>
    /// <param name="encryption">Encrypts and decrypts ContextData.</param>
    /// <param name="flows">
    /// Names, per flow, the secret manager and key that encrypt its suspended executions. There is no
    /// process-wide key: each record is encrypted and decrypted under the key its own flow names.
    /// </param>
    /// <param name="logger">The logger.</param>
    public DatabaseExecutionStore(
        IConfigurationGatewayProvider gateways,
        IAuthenticationContextAccessor authContextAccessor,
        IEncryptionCommandExecutor encryption,
        IAuthenticationFlowProvider flows,
        ILogger<DatabaseExecutionStore>? logger = null)
    {
        _gateways = gateways;
        _authContextAccessor = authContextAccessor;
        _encryption = encryption;
        _flows = flows;
        _logger = logger ?? NullLogger<DatabaseExecutionStore>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<string>> Suspend(
        ExecutionRecord record, CancellationToken cancellationToken = default)
    {
        if (record is null)
            return Failure.From(DatabaseExecutionStoreLog<DatabaseExecutionStore>.RecordMissing(_logger));

        using var scope = new SystemAuthenticationContextScope(_authContextAccessor);

        var flow = await _flows.Get(record.FlowName, cancellationToken).ConfigureAwait(false);
        if (!flow.HasSucceeded(out var flowValue))
            return flow.PassUp<string>();

        if (flowValue!.SecretManagerName is not { } secretManagerName || flowValue.SecretKeyName is not { } secretKeyName)
            return Failure.From(DatabaseExecutionStoreLog<DatabaseExecutionStore>.NoExecutionKey(_logger, record.FlowName));

        var token = Base64Url(RandomNumberGenerator.GetBytes(32));
        var hash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token));

        var contextData = await _encryption.Execute(
            new EncryptCommand
            {
                SecretManagerName = secretManagerName,
                SecretKeyName = secretKeyName,
                Plaintext = JsonSerializer.SerializeToUtf8Bytes(AuthenticationContextData.FromContext(record.Context)),
            },
            cancellationToken).ConfigureAwait(false);
        if (!contextData.HasSucceeded(out var contextDataValue))
            return contextData.PassUp<string>();

        var call = Insert.Into<AuthenticationExecutionEntity>(ExecutionContainer)
            .DataStore(AuthenticationStepTypes.StateConnection)
            .Path(PathName)
            .Value(new AuthenticationExecutionEntity
            {
                Id = record.Id,
                FlowName = record.FlowName,
                ResumeTokenHash = hash,
                ContextData = contextDataValue!,
                CurrentStepIndex = record.CurrentStepIndex,
                ExpiresAt = record.ExpiresAt,
            });

        var result = await _gateways.Execute<int>(AuthenticationStepTypes.StateConnection, call, cancellationToken).ConfigureAwait(false);
        if (result.IsCancelled) return result.PassUp<string>();

        if (!result.HasSucceeded(out _))
        {
            DatabaseExecutionStoreLog<DatabaseExecutionStore>.SuspendWriteFailed(_logger, record.Id);
            return result.PassUp<string>();
        }

        DatabaseExecutionStoreLog<DatabaseExecutionStore>.Suspended(_logger, record.Id, record.FlowName, record.CurrentStepIndex);
        return Result<string>.Succeeded(token);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ExecutionRecord>> TryConsume(
        string resumeToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(resumeToken))
            return Failure.From(DatabaseExecutionStoreLog<DatabaseExecutionStore>.TokenMissing(_logger));

        using var scope = new SystemAuthenticationContextScope(_authContextAccessor);

        var hash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(resumeToken));
        var now = DateTimeOffset.UtcNow;

        var consumeCall = Update.In<AuthenticationExecutionConsumeUpdate>(ExecutionContainer)
            .DataStore(AuthenticationStepTypes.StateConnection)
            .Path(PathName)
            .Where(nameof(AuthenticationExecutionEntity.ResumeTokenHash), hash)
            .Where(nameof(AuthenticationExecutionEntity.ConsumedAt), new IsNullOperator(), null)
            .Where(nameof(AuthenticationExecutionEntity.ExpiresAt), new GreaterThanOperator(), now)
            .Value(new AuthenticationExecutionConsumeUpdate { ConsumedAt = now });

        var consumeResult = await _gateways.Execute<int>(AuthenticationStepTypes.StateConnection, consumeCall, cancellationToken).ConfigureAwait(false);
        // An update that broke says nothing about the token: it passes up, never as a token that cannot be resumed (FDW-10742).
        if (!consumeResult.HasSucceeded(out var consume))
            return consumeResult.PassUp<ExecutionRecord>();

        if (consume != 1)
        {
            // Missing, expired, and already-consumed all land here, identically — see the table's
            // own MS_Description. Distinguishing them would tell a caller a token was real, only stale.
            return Failure.From(DatabaseExecutionStoreLog<DatabaseExecutionStore>.NotResumable(_logger));
        }

        // Safe now, not a race: the row is exclusively ours the moment the guarded UPDATE above
        // reports 1 row affected, so reading it back is a plain lookup on a row nobody else can touch.
        var readCall = Query.From<AuthenticationExecutionEntity>(AuthenticationStepTypes.StateConnection, PathName, ExecutionContainer)
            .Where(r => r.ResumeTokenHash).Equal(hash)
            .Build();

        var readResult = await _gateways.Execute<IEnumerable<AuthenticationExecutionEntity>>(AuthenticationStepTypes.StateConnection, readCall, cancellationToken)
            .ConfigureAwait(false);
        if (readResult.IsCancelled) return readResult.PassUp<ExecutionRecord>();

        if (!readResult.HasSucceeded(out var read))
        {
            DatabaseExecutionStoreLog<DatabaseExecutionStore>.ConsumeReadBackFailed(_logger);
            return readResult.PassUp<ExecutionRecord>();
        }

        var entity = read!.FirstOrDefault();
        if (entity is null)
            return Failure.From(DatabaseExecutionStoreLog<DatabaseExecutionStore>.ConsumeReadBackFailed(_logger));

        var insertConsumed = Insert.Into<ConsumedResumeTokenEntity>(ConsumedTokenContainer)
            .DataStore(AuthenticationStepTypes.StateConnection)
            .Path(PathName)
            .Value(new ConsumedResumeTokenEntity { ResumeTokenHash = hash, ExpiresAt = entity.ExpiresAt });

        var consumedTokenResult = await _gateways.Execute<int>(AuthenticationStepTypes.StateConnection, insertConsumed, cancellationToken).ConfigureAwait(false);
        // The execution row is already consumed and unresumable either way — this only affects
        // whether a later replay is reported as "already consumed" instead of "never existed" once
        // a future sweep removes the execution row. Logged, not fatal to this call.
        consumedTokenResult.LogAndEnd(reason => DatabaseExecutionStoreLog<DatabaseExecutionStore>.ConsumedTokenWriteFailed(_logger, entity.Id, reason.Message));

        return await Restored(entity, cancellationToken).ConfigureAwait(false);
    }

    // The consumed row's context, decrypted by its flow's execution key, as the record the flow resumes from.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ExecutionRecord>> Restored(AuthenticationExecutionEntity entity, CancellationToken cancellationToken)
    {
        var flow = await _flows.Get(entity.FlowName, cancellationToken).ConfigureAwait(false);
        if (!flow.HasSucceeded(out var flowValue))
            return flow.PassUp<ExecutionRecord>();

        if (flowValue!.SecretManagerName is not { } secretManagerName || flowValue.SecretKeyName is not { } secretKeyName)
            return Failure.From(DatabaseExecutionStoreLog<DatabaseExecutionStore>.NoExecutionKey(_logger, entity.FlowName));

        var plaintext = await _encryption.Execute(
            new DecryptCommand
            {
                SecretManagerName = secretManagerName,
                SecretKeyName = secretKeyName,
                Ciphertext = entity.ContextData,
            },
            cancellationToken).ConfigureAwait(false);
        if (!plaintext.HasSucceeded(out var plaintextValue))
            return plaintext.PassUp<ExecutionRecord>();

        var contextData = JsonSerializer.Deserialize<AuthenticationContextData>(plaintextValue!);
        if (contextData is null)
        {
            return Failure.From(DatabaseExecutionStoreLog<DatabaseExecutionStore>.ContextDataUnreadable(_logger, entity.Id));
        }

        var context = contextData.ToContext();
        if (!context.HasSucceeded(out var contextValue))
            return context.PassUp<ExecutionRecord>();

        DatabaseExecutionStoreLog<DatabaseExecutionStore>.Consumed(_logger, entity.Id, entity.FlowName);
        return Result<ExecutionRecord>.Succeeded(new ExecutionRecord
        {
            Id = entity.Id,
            FlowName = entity.FlowName,
            Context = contextValue!,
            CurrentStepIndex = entity.CurrentStepIndex,
            ExpiresAt = entity.ExpiresAt,
        });
    }

    private static string Base64Url(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

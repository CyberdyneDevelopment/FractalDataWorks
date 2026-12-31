using System;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Security.Encryption.Logging;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.SecretManagers;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Commands;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Security.Encryption;

/// <summary>
/// AES-256-GCM implementation of <see cref="IEncryptionCommandExecutor"/>. The key is resolved by
/// name from whichever secret manager the command names — the same resolution path
/// <c>SecretManagerSigningCredentialProvider</c> already uses for the JWT signing key — never
/// configuration, never a file beside the application.
/// </summary>
/// <remarks>
/// <para>
/// Storage format is <c>nonce (12 bytes) || ciphertext || tag (16 bytes)</c>, one concatenated blob so
/// a caller has exactly one thing to persist and one thing to read back. The nonce is generated fresh
/// per call — an AES-GCM nonce must never repeat under the same key, and letting the caller supply one
/// would just move that invariant somewhere it can be gotten wrong.
/// </para>
/// <para>
/// Resolved keys are cached per (secret manager, key name) for <see cref="_cacheLifetime"/>, the same
/// way <c>SecretManagerSigningCredentialProvider</c> caches the JWT signing key. A secret manager is
/// not always cheap to call — <c>Fdw.Services.SecretManagers.AzureKeyVault</c> is a network round-trip
/// — and this executor sits in the hot path of every flow suspend and resume, not a once-per-startup
/// read. A rotation still takes effect once the cache entry expires, without a restart.
/// </para>
/// </remarks>
public sealed class AesGcmEncryptionCommandExecutor : IEncryptionCommandExecutor, IDisposable
{
    private const int NonceSizeBytes = 12;
    private const int TagSizeBytes = 16;
    private const int KeySizeBytes = 32;

    private readonly ISecretManagerProvider _secrets;
    private readonly IAuthenticationContextAccessor _authenticationContext;
    private readonly TimeSpan _cacheLifetime;
    private readonly ILogger<AesGcmEncryptionCommandExecutor> _logger;
    private readonly ConcurrentDictionary<string, CachedKey> _cache = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Initializes a new instance of the <see cref="AesGcmEncryptionCommandExecutor"/> class.</summary>
    /// <param name="secrets">Resolves the configured secret manager.</param>
    /// <param name="authenticationContext">The ambient caller, set to the platform's scope for the lookup of the configured manager (FDW-9246).</param>
    /// <param name="cacheLifetime">How long a resolved key is reused before it is fetched again.</param>
    /// <param name="logger">The logger.</param>
    public AesGcmEncryptionCommandExecutor(
        ISecretManagerProvider secrets,
        IAuthenticationContextAccessor authenticationContext,
        TimeSpan cacheLifetime,
        ILogger<AesGcmEncryptionCommandExecutor>? logger = null)
    {
        _secrets = secrets;
        _authenticationContext = authenticationContext;

        // Why a throw here and a result everywhere else: a constructor cannot return a result, and a
        // zero or negative lifetime would silently mean "never cache" — a secret-manager round trip
        // on every suspend and resume.
        if (cacheLifetime <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(cacheLifetime), cacheLifetime, "The key cache lifetime must be positive.");

        _cacheLifetime = cacheLifetime;
        _logger = logger ?? NullLogger<AesGcmEncryptionCommandExecutor>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<byte[]>> Execute(
        EncryptCommand command, CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Failure.From(EncryptionLog<AesGcmEncryptionCommandExecutor>.RequiredValueMissing(_logger, nameof(EncryptCommand)));

        if (command.Plaintext is null)
            return Failure.From(EncryptionLog<AesGcmEncryptionCommandExecutor>.RequiredValueMissing(_logger, nameof(EncryptCommand.Plaintext)));

        var key = await ResolveKey(command.SecretManagerName, command.SecretKeyName, cancellationToken)
            .ConfigureAwait(false);
        if (!key.HasSucceeded(out var keyValue))
            return key.PassUp<byte[]>();

        var nonce = RandomNumberGenerator.GetBytes(NonceSizeBytes);
        var ciphertext = new byte[command.Plaintext.Length];
        var tag = new byte[TagSizeBytes];

        using (var aes = new AesGcm(keyValue!, TagSizeBytes))
        {
            aes.Encrypt(nonce, command.Plaintext, ciphertext, tag);
        }

        var blob = new byte[NonceSizeBytes + ciphertext.Length + TagSizeBytes];
        Buffer.BlockCopy(nonce, 0, blob, 0, NonceSizeBytes);
        Buffer.BlockCopy(ciphertext, 0, blob, NonceSizeBytes, ciphertext.Length);
        Buffer.BlockCopy(tag, 0, blob, NonceSizeBytes + ciphertext.Length, TagSizeBytes);

        EncryptionLog<AesGcmEncryptionCommandExecutor>.Encrypted(_logger, command.SecretManagerName, command.SecretKeyName);
        return Result<byte[]>.Succeeded(blob);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<byte[]>> Execute(
        DecryptCommand command, CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Failure.From(EncryptionLog<AesGcmEncryptionCommandExecutor>.RequiredValueMissing(_logger, nameof(DecryptCommand)));

        if (command.Ciphertext is null)
            return Failure.From(EncryptionLog<AesGcmEncryptionCommandExecutor>.RequiredValueMissing(_logger, nameof(DecryptCommand.Ciphertext)));

        if (command.Ciphertext.Length < NonceSizeBytes + TagSizeBytes)
            return Failure.From(EncryptionLog<AesGcmEncryptionCommandExecutor>.CiphertextTooShort(_logger));

        var key = await ResolveKey(command.SecretManagerName, command.SecretKeyName, cancellationToken)
            .ConfigureAwait(false);
        if (!key.HasSucceeded(out var keyValue))
            return key.PassUp<byte[]>();

        var nonce = new byte[NonceSizeBytes];
        var tag = new byte[TagSizeBytes];
        var ciphertextLength = command.Ciphertext.Length - NonceSizeBytes - TagSizeBytes;
        var ciphertext = new byte[ciphertextLength];
        var plaintext = new byte[ciphertextLength];

        Buffer.BlockCopy(command.Ciphertext, 0, nonce, 0, NonceSizeBytes);
        Buffer.BlockCopy(command.Ciphertext, NonceSizeBytes, ciphertext, 0, ciphertextLength);
        Buffer.BlockCopy(command.Ciphertext, NonceSizeBytes + ciphertextLength, tag, 0, TagSizeBytes);

        try
        {
            using var aes = new AesGcm(keyValue!, TagSizeBytes);
            aes.Decrypt(nonce, ciphertext, tag, plaintext);
        }
        catch (CryptographicException ex)
        {
            // Carried rather than swallowed: a tag mismatch means tampering or the wrong key, and
            // neither leaks any material — the exception's own message names neither plaintext nor key.
            return Failure.From(EncryptionLog<AesGcmEncryptionCommandExecutor>.DecryptionFailed(_logger, ex, command.SecretKeyName));
        }

        EncryptionLog<AesGcmEncryptionCommandExecutor>.Decrypted(_logger, command.SecretManagerName, command.SecretKeyName);
        return Result<byte[]>.Succeeded(plaintext);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<byte[]>> ResolveKey(
        string secretManagerName, string keyName, CancellationToken cancellationToken)
    {
        // Why checked here and not left to the secret manager: GetSecretManagerCommand throws on an
        // empty key name, and an empty manager name would only fail later as "unresolved".
        if (string.IsNullOrWhiteSpace(secretManagerName))
            return Failure.From(EncryptionLog<AesGcmEncryptionCommandExecutor>.RequiredValueMissing(_logger, nameof(EncryptCommand.SecretManagerName)));

        if (string.IsNullOrWhiteSpace(keyName))
            return Failure.From(EncryptionLog<AesGcmEncryptionCommandExecutor>.RequiredValueMissing(_logger, nameof(EncryptCommand.SecretKeyName)));

        var cacheKey = CacheKey(secretManagerName, keyName);
        if (_cache.TryGetValue(cacheKey, out var hit) && hit.LoadedAt.Add(_cacheLifetime) > DateTimeOffset.UtcNow)
        {
            EncryptionLog<AesGcmEncryptionCommandExecutor>.KeyReused(_logger, secretManagerName, keyName);
            return Result<byte[]>.Succeeded(hit.Key);
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Why checked again: another caller may have loaded the key while this one waited.
            if (_cache.TryGetValue(cacheKey, out hit) && hit.LoadedAt.Add(_cacheLifetime) > DateTimeOffset.UtcNow)
                return Result<byte[]>.Succeeded(hit.Key);

            // The manager is the one the platform's own option names (the stores that encrypt state state it), so it is resolved, and the key read, in the platform's scope (FDW-9246).
            var manager = await _secrets.Resolve(_authenticationContext, secretManagerName, cancellationToken).ConfigureAwait(false);
            // Why Caused: the received result passes up whole, so a cancel stays cancelled (FDW-6830).
            if (!manager.HasSucceeded(out var managerValue))
                return manager.Caused(EncryptionLog<AesGcmEncryptionCommandExecutor>.SecretManagerUnresolved(_logger, secretManagerName)).WithoutValue().PassUp<byte[]>();

            if (managerValue is null)
                return Failure.From(EncryptionLog<AesGcmEncryptionCommandExecutor>.SecretManagerUnresolved(_logger, secretManagerName));

            var secret = await managerValue
                .ExecuteInPlatformScope(_authenticationContext, new GetSecretManagerCommand(container: null, secretKey: keyName), cancellationToken)
                .ConfigureAwait(false);
            if (!secret.HasSucceeded(out var secretValue))
                return secret.Caused(EncryptionLog<AesGcmEncryptionCommandExecutor>.KeyUnreadable(_logger, keyName)).WithoutValue().PassUp<byte[]>();

            if (secretValue is null)
                return Failure.From(EncryptionLog<AesGcmEncryptionCommandExecutor>.KeyUnreadable(_logger, keyName));

            byte[] key;
            try
            {
                key = secretValue.AccessStringValue(Convert.FromBase64String);
            }
            catch (FormatException ex)
            {
                return Failure.From(EncryptionLog<AesGcmEncryptionCommandExecutor>.KeyNotBase64(_logger, ex, keyName));
            }

            if (key.Length != KeySizeBytes)
                return Failure.From(EncryptionLog<AesGcmEncryptionCommandExecutor>.KeyMalformed(_logger, keyName));

            _cache[cacheKey] = new CachedKey(key, DateTimeOffset.UtcNow);
            EncryptionLog<AesGcmEncryptionCommandExecutor>.KeyLoaded(_logger, secretManagerName, keyName);
            return Result<byte[]>.Succeeded(key);
        }
        finally
        {
            _gate.Release();
        }
    }

    // Why a separator no secret manager or key name can contain: ("a", "b/c") and ("a/b", "c") must
    // never share an entry.
    private static string CacheKey(string secretManagerName, string keyName)
        => string.Concat(secretManagerName, "\u0000", keyName);

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();
}

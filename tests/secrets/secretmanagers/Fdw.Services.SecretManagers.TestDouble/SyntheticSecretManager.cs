using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Aegis.Abstractions;
using Fdw.Results;
using Fdw.Services.SecretManager;
using Fdw.Services.SecretManagers;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Abstractions.Results;
using Fdw.Services.SecretManagers.Commands;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.SecretManagers.TestDouble;

/// <summary>
/// Test-owned <see cref="ISecretManager"/> that resolves secrets from environment variables.
/// </summary>
/// <remarks>
/// Deliberately minimal: the Aegis non-exposure suite only ever issues
/// <see cref="GetSecretManagerCommand"/>, so every other verb fails loud rather than pretending to
/// succeed. A stub that quietly returned success for an unimplemented verb would let a future test
/// pass while proving nothing.
/// </remarks>
public sealed class SyntheticSecretManager
    : SecretManagerServiceBase<GetSecretManagerCommand, SyntheticSecretManagerConfiguration, SyntheticSecretManager>
{
    private readonly string _prefix;

    /// <summary>
    /// Initializes a new instance of the <see cref="SyntheticSecretManager"/> class.
    /// </summary>
    /// <param name="logger">The logger for this service.</param>
    /// <param name="configuration">The declared configuration, supplying the lookup prefix.</param>
    public SyntheticSecretManager(ILogger<SyntheticSecretManager> logger, SyntheticSecretManagerConfiguration configuration)
        : base(logger, configuration)
        => _prefix = configuration.Prefix;

    /// <inheritdoc />
    public override async Task<Result<object?>> Execute(ISecretManagerCommand managementCommand, CancellationToken cancellationToken = default)
    {
        if (managementCommand is not GetSecretManagerCommand get)
            return Failure.From(SecretManagerResultCodes.ByName("NoHandlerFound"));

        var typed = await Execute(get, cancellationToken).ConfigureAwait(false);
        return typed.HasSucceeded(out var typedValue)
            ? typedValue is null ? Result<object?>.NoValue() : Result<object?>.Succeeded(typedValue)
            : typed.PassUp<object?>();
    }

    /// <inheritdoc />
    public override Task<Result<TResult>> Execute<TResult>(ISecretManagerCommand<TResult> managementCommand, CancellationToken cancellationToken = default)
    {
        if (managementCommand is not GetSecretManagerCommand get || get.SecretKey is null)
            return Task.FromResult<Result<TResult>>(Failure.From(SecretManagerResultCodes.ByName("NoHandlerFound")));

        var variable = _prefix + get.SecretKey;

        var value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(value))
            return Task.FromResult<Result<TResult>>(Failure.From(AegisResultCodes.ByName("SecretResolutionFailed"), ResultDetails.Create("Variable", variable)));

        return Task.FromResult(
            new SecretValue(get.SecretKey, value) is TResult secret
                ? Result<TResult>.Succeeded(secret)
                : Failure.From(SecretManagerResultCodes.ByName("NoHandlerFound")));
    }

    /// <inheritdoc />
    public override async Task<Result> Execute(GetSecretManagerCommand command, CancellationToken cancellationToken = default)
        => (await Execute((ISecretManagerCommand)command, cancellationToken).ConfigureAwait(false)).WithoutValue();

    /// <inheritdoc />
    public override Task<Result<T>> Execute<T>(GetSecretManagerCommand command, CancellationToken cancellationToken = default)
        => Execute<T>((ISecretManagerCommand<T>)(object)command, cancellationToken);

    /// <inheritdoc />
    public override Task<Result> ExecuteBatch(IReadOnlyList<ISecretManagerCommand> commands, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(
            Failure.From(SecretManagerResultCodes.ByName("NoHandlerFound")));

    /// <inheritdoc />
    public override Result ValidateCommand(ISecretManagerCommand managementCommand)
        => managementCommand is GetSecretManagerCommand
            ? Result.Succeeded()
            : Failure.From(SecretManagerResultCodes.ByName("NoHandlerFound"));
}

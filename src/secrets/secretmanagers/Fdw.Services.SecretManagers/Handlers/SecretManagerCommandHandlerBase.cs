using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Abstractions.Handlers;
using Fdw.Services.SecretManagers.Results;

namespace Fdw.Services.SecretManagers.Handlers;

/// <summary>
/// Strongly-typed handler base: knows its command and result types, so the manager never has to
/// DynamicInvoke the delegate or reflect over the returned task.
/// </summary>
/// <typeparam name="TCommand">The specific command type this handler processes.</typeparam>
/// <typeparam name="TResult">The result type returned by this handler.</typeparam>
/// <remarks>
/// Inherit from this class to create new command handlers. Each handler should be decorated with
/// <c>[TypeOption(typeof(YourImplCommandHandlers), "CommandTypeName")]</c> to register with the
/// per-implementation TypeCollection.
/// </remarks>
[ExcludeFromCodeCoverage(Justification = "Abstract base class")]
public abstract class SecretManagerCommandHandlerBase<TCommand, TResult>
    : SecretManagerCommandHandlerBase
    where TCommand : ISecretManagerCommand<TResult>
{
    /// <summary>
    /// Initializes the base handler with identifier, name, and execution delegate.
    /// </summary>
    /// <param name="name">The command type name (e.g., "GetSecret").</param>
    protected SecretManagerCommandHandlerBase(string name) : base(name)
    {
        ExecuteFunc = new Func<TCommand, ISecretManagerExecutionContext, CancellationToken, Task<IGenericResult<TResult>>>(Execute);
    }

    /// <inheritdoc />
    public override Type CommandTypeClass => typeof(TCommand);

    /// <inheritdoc />
    public override Type ResultType => typeof(TResult);

    /// <summary>
    /// Gets the command type name (alias for Name).
    /// </summary>
    public string CommandType => Name;

    /// <inheritdoc />
    public override Delegate ExecuteFunc { get; }

    /// <inheritdoc />
    public override async Task<IGenericResult<object?>> InvokeBoxed(
        ISecretManagerCommand command,
        ISecretManagerExecutionContext context,
        CancellationToken cancellationToken)
    {
        var result = await Execute((TCommand)command, context, cancellationToken).ConfigureAwait(false);
        return result.IsSuccess
            ? GenericResult<object?>.Success(result.Value)
            : result.ToNewResult<object?>();
    }

    /// <summary>
    /// Executes the strongly-typed command. Override this in derived classes.
    /// </summary>
    /// <param name="command">The command to execute.</param>
    /// <param name="context">The execution context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The strongly-typed result.</returns>
    protected abstract Task<IGenericResult<TResult>> Execute(
        TCommand command,
        ISecretManagerExecutionContext context,
        CancellationToken cancellationToken);

    /// <inheritdoc />
    public override IGenericResult Validate(ISecretManagerCommand command, ILogger logger)
    {
        if (command is null)
        {
            return GenericResult.Failure(SecretManagerResultCodes.ByName("CommandNull"), logger);
        }

        if (command is not TCommand)
        {
            return GenericResult.Failure(
                SecretManagerResultCodes.ByName("CommandTypeMismatch"),
                logger,
                ResultDetails.Create()
                    .With("ExpectedType", typeof(TCommand).Name)
                    .With("ActualType", command.GetType().Name));
        }

        if (!string.Equals(command.CommandType, CommandType, StringComparison.Ordinal))
        {
            return GenericResult.Failure(
                SecretManagerResultCodes.ByName("CommandTypeNameMismatch"),
                logger,
                ResultDetails.Create()
                    .With("ExpectedType", CommandType)
                    .With("ActualType", command.CommandType));
        }

        return ValidateTypedCommand((TCommand)command, logger);
    }

    /// <summary>
    /// Validates the strongly-typed command. Override to add command-specific validation.
    /// </summary>
    /// <param name="command">The command to validate.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>Validation result.</returns>
    protected virtual IGenericResult ValidateTypedCommand(TCommand command, ILogger logger)
    {
        return GenericResult.Success();
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Sql.Commands.Abstractions.Results;
using Fdw.Sql.Workspace;
using Microsoft.Extensions.Logging;

namespace Fdw.Sql.Commands.Abstractions;

/// <summary>Non-generic translator base. Each translator is itself a TypeOption (discoverable by name).</summary>
public abstract class SqlCommandTranslatorBase : TypeOptionBase<SqlCommandTranslatorBase>, ISqlCommandTranslator
{
    /// <summary>Sentinel ctor.</summary>
    protected SqlCommandTranslatorBase()
        : base(0, string.Empty, string.Empty, string.Empty, string.Empty, "SqlCommandTranslator")
    { }

    /// <summary>Initializes a new translator.</summary>
    protected SqlCommandTranslatorBase(string name, string description)
        : base(name, name, name, description, "SqlCommandTranslator")
    { }

    /// <inheritdoc/>
    public abstract Type CommandType { get; }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<ISqlCommandResult>> Execute(ISqlCommand command, ISqlWorkspace workspace, ILogger logger, CancellationToken cancellationToken = default);
}

/// <summary>Typed translator base. Down-casts the command and dispatches to <see cref="Translate"/>.</summary>
public abstract class SqlCommandTranslatorBase<TCommand, TResult> : SqlCommandTranslatorBase, ISqlCommandTranslator<TCommand, TResult>
    where TCommand : ISqlCommand
    where TResult : ISqlCommandResult
{
    /// <inheritdoc/>
    public override Type CommandType => typeof(TCommand);

    /// <summary>Sentinel ctor.</summary>
    protected SqlCommandTranslatorBase() : base() { }

    /// <summary>Initializes a new typed translator.</summary>
    protected SqlCommandTranslatorBase(string name, string description) : base(name, description) { }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<ISqlCommandResult>> Execute(ISqlCommand command, ISqlWorkspace workspace, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (command is not TCommand typed)
        {
            return Failure.From(SqlResultCodes.CommandExecutionFailed,
                logger, ResultDetails.Create("Expected", typeof(TCommand).Name).With("Actual", command.GetType().Name));
        }
        var result = await Translate(typed, workspace, cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out _))
        {
            return result.WithDetails(ResultDetails.Create("Message", result.IsFailure ? result.FailureReason().Message : result.CurrentMessage ?? string.Empty)).WithoutValue()
                .PassUp<ISqlCommandResult>();
        }
        // Re-typed whole, so a None stays a None and is never forced into a success (FDW-8862).
        return result.As<TResult, ISqlCommandResult>();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<TResult>> Translate(TCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default);
}

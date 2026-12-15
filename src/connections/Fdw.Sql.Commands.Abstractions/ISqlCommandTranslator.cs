using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Sql.Workspace;
using Microsoft.Extensions.Logging;

namespace Fdw.Sql.Commands.Abstractions;

/// <summary>Non-generic SQL command translator surface used by the handler / registry.</summary>
public interface ISqlCommandTranslator
{
    /// <summary>The command type this translator handles.</summary>
    Type CommandType { get; }

    /// <summary>Executes the command against the workspace.</summary>
    /// <param name="command">The command.</param>
    /// <param name="workspace">The workspace it runs against.</param>
    /// <param name="logger">The logger a failure this translator makes writes its line to.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The command's result, or its failure.</returns>
    Task<IGenericResult<ISqlCommandResult>> Execute(ISqlCommand command, ISqlWorkspace workspace, ILogger logger, CancellationToken cancellationToken = default);
}

/// <summary>Typed SQL command translator surface.</summary>
public interface ISqlCommandTranslator<in TCommand, TResult> : ISqlCommandTranslator
    where TCommand : ISqlCommand
    where TResult : ISqlCommandResult
{
    /// <summary>Strongly-typed entry point.</summary>
    Task<IGenericResult<TResult>> Translate(TCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default);
}

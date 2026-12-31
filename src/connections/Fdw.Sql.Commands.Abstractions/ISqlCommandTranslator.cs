using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Sql.Workspace;
using Microsoft.Extensions.Logging;

namespace Fdw.Sql.Commands.Abstractions;

/// <summary>Non-generic SQL command translator surface used by the handler / registry.</summary>
/// <remarks>
/// Why it is an <see cref="ITypeOption{TKey, TValue}"/>: the nine translator collections return this interface from their lookups, and the
/// generator builds those lookups on the Id and Name an option carries. Like <see cref="ISqlCommand"/> and <see cref="ISqlCommandCategory"/>,
/// it names the option base the collection collects; without it the generated collection does not compile (FDW-5893).
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ISqlCommandTranslator : ITypeOption<int, SqlCommandTranslatorBase>
{
    /// <summary>The command type this translator handles.</summary>
    Type CommandType { get; }

    /// <summary>Executes the command against the workspace.</summary>
    /// <param name="command">The command.</param>
    /// <param name="workspace">The workspace it runs against.</param>
    /// <param name="logger">The logger a failure this translator makes writes its line to.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The command's result, or its failure.</returns>
    Task<Result<ISqlCommandResult>> Execute(ISqlCommand command, ISqlWorkspace workspace, ILogger logger, CancellationToken cancellationToken = default);
}

/// <summary>Typed SQL command translator surface.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ISqlCommandTranslator<in TCommand, TResult> : ISqlCommandTranslator
    where TCommand : ISqlCommand
    where TResult : ISqlCommandResult
{
    /// <summary>Strongly-typed entry point.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<TResult>> Translate(TCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default);
}

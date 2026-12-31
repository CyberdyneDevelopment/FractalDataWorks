using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Sql.Commands.Abstractions;

/// <summary>Orchestrates command execution: looks up the translator, runs it, and propagates the result.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ISqlCommandHandler
{
    /// <summary>Execute a command. Returns the translator's result.</summary>
    Task<Result<ISqlCommandResult>> Execute(ISqlCommand command, CancellationToken cancellationToken = default);
}

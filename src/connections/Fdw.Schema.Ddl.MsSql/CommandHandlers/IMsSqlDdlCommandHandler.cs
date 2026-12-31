using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Schema.Ddl.Commands;
using Microsoft.Extensions.Logging;

namespace Fdw.Schema.Ddl.MsSql.CommandHandlers;

/// <summary>Writes the SQL Server statement of one kind of DDL command and lists the names it writes into it.</summary>
[ReturnsResultCodeRange(20000, 29999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface IMsSqlDdlCommandHandler : ITypeOption<int, IMsSqlDdlCommandHandler>
{
    /// <summary>Writes the statement for the command.</summary>
    /// <param name="command">The command, of the type this handler carries out.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The statement, or the refusal.</returns>
    Result<string> Generate(IDdlCommand command, ILogger logger);

    /// <summary>Lists every name the command writes into SQL, each of which the dialect must be able to quote.</summary>
    /// <param name="command">The command, of the type this handler carries out.</param>
    /// <returns>The names.</returns>
    IEnumerable<string?> NamesIn(IDdlCommand command);
}

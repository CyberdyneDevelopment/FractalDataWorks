using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Schema.Ddl.Commands;
using Microsoft.Extensions.Logging;

namespace Fdw.Schema.Ddl.MsSql.CommandHandlers;

/// <summary>Writes the SQL Server statement of a DropIndex command.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(MsSqlDdlCommandHandlers), "DropIndex")]
public sealed class DropIndexDdlCommandHandler : MsSqlDdlCommandHandlerBase<DropIndexCommand>
{
    /// <summary>Initializes a new instance of the <see cref="DropIndexDdlCommandHandler"/> class.</summary>
    public DropIndexDdlCommandHandler()
        : base("DropIndex")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    protected override Result<string> Write(DropIndexCommand command, ILogger logger) =>
        Result<string>.Succeeded(MsSqlDdlGenerator.GenerateDropIndex(command));

    /// <inheritdoc/>
    protected override IEnumerable<string?> NamesOf(DropIndexCommand command) =>
        [.. MsSqlDdlGenerator.Stated(command.SchemaName), command.TableName, command.IndexName];
}

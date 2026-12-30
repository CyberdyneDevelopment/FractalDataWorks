using System.Collections.Generic;
using Fdw.Commands.Data.Abstractions;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>
/// How a database carries out a maintenance command (FDW-10372): a query that answers the statements to run.
/// </summary>
/// <remarks>
/// The query answers one row for each piece of work, with four text columns. The database quotes the names it puts into a statement.
/// <list type="bullet">
/// <item><see cref="TargetColumn"/>: the index, table, database or server.</item>
/// <item><see cref="ActionColumn"/>: what is done to it.</item>
/// <item><see cref="StatementColumn"/>: the statement that does it; null when it is left as it is.</item>
/// <item><see cref="ProblemColumn"/>: why it cannot be done; null when it can. One problem stops the command before anything runs.</item>
/// </list>
/// </remarks>
/// <param name="Query">The query.</param>
/// <param name="Parameters">The values of the named parameters the statements use.</param>
public sealed record MaintenancePlan(MaintenanceStatement Query, IReadOnlyList<ScriptParameter> Parameters)
{
    /// <summary>The query's column for the index, table, database or server.</summary>
    public const string TargetColumn = "Target";

    /// <summary>The query's column for what is done.</summary>
    public const string ActionColumn = "Action";

    /// <summary>The query's column for the statement.</summary>
    public const string StatementColumn = "Statement";

    /// <summary>The query's column for why it cannot be done.</summary>
    public const string ProblemColumn = "Problem";
}

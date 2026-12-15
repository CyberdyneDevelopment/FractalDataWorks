using Fdw.Commands.Data.Abstractions.Logging;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>What a connection kind does with a query that claims its rows (<see cref="IQueryCommand.ClaimsRows"/>, FDW-9487).</summary>
/// <remarks>
/// A claim is honoured or refused, never run as a plain read: a plain read holds nothing, so a second write of the same member would reach
/// its rows and the two writes could deadlock or overwrite each other. A kind whose queries can hold rows for the unit of work they run in
/// (an update lock in SQL Server, <c>FOR UPDATE</c> in PostgreSQL) asks <see cref="OneContainer"/> and renders the claim; every other kind
/// asks <see cref="Refused"/> before it builds anything.
/// </remarks>
public static class QueryClaims
{
    /// <summary>Refuses a claim, for a kind that cannot hold rows; any other command passes.</summary>
    /// <param name="command">The command to be translated.</param>
    /// <param name="containerName">The container the command reads.</param>
    /// <param name="kind">The connection kind, in the words a failure uses.</param>
    /// <param name="logger">The logger.</param>
    public static IGenericResult Refused(IDataCommand command, string containerName, string kind, ILogger logger)
        => command is IQueryCommand { ClaimsRows: true }
            ? GenericResult.Failure(QueryClaimLog.NotHonoured(logger, containerName, kind))
            : GenericResult.Success();

    /// <summary>
    /// Refuses a claim sent to a gateway on its own, for every entry of a gateway that runs a command outside a unit of work; any other
    /// command passes. A unit of work runs its commands on its own transaction and is not asked.
    /// </summary>
    /// <param name="command">The command sent to the gateway.</param>
    /// <param name="containerName">The container or data set the command reads.</param>
    /// <param name="logger">The logger.</param>
    public static IGenericResult OutsideUnit(IDataCommand command, string containerName, ILogger logger)
        => command is IQueryCommand { ClaimsRows: true }
            ? GenericResult.Failure(QueryClaimLog.OutsideUnit(logger, containerName))
            : GenericResult.Success();

    /// <summary>
    /// For a kind that honours a claim: refuses a claim that joins, stacks, groups or pages, and traces one it will run; a query that
    /// claims nothing passes.
    /// </summary>
    /// <param name="command">The query to be translated.</param>
    /// <param name="containerName">The container the query reads.</param>
    /// <param name="kind">The connection kind, in the words a trace uses.</param>
    /// <param name="logger">The logger.</param>
    public static IGenericResult OneContainer(IQueryCommand command, string containerName, string kind, ILogger logger)
    {
        if (!command.ClaimsRows)
            return GenericResult.Success();

        if (command.Joins.Count > 0 || command.Unions.Count > 0 || command.Aggregation is not null || command.Paging is not null)
            return GenericResult.Failure(QueryClaimLog.NotOneContainer(logger, containerName));

        QueryClaimLog.Honoured(logger, containerName, kind);
        return GenericResult.Success();
    }
}

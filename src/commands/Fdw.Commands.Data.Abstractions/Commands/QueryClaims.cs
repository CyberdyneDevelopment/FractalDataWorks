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
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="command">The command to be translated.</param>
    /// <param name="containerName">The container the command reads.</param>
    /// <param name="kind">The connection kind, in the words a failure uses.</param>
    /// <param name="logger">The logger.</param>
    [ReturnsResultCodes(62040)]
    public static Result Refused<TOwner>(IDataCommand command, string containerName, string kind, ILogger<TOwner> logger)
        => command is IQueryCommand { ClaimsRows: true }
            ? Failure.From(QueryClaimLog<TOwner>.NotHonoured(logger, containerName, kind))
            : Result.Succeeded();

    /// <summary>
    /// Refuses a claim sent to a gateway on its own, for every entry of a gateway that runs a command outside a unit of work; any other
    /// command passes. A unit of work runs its commands on its own transaction and is not asked.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="command">The command sent to the gateway.</param>
    /// <param name="containerName">The container or data set the command reads.</param>
    /// <param name="logger">The logger.</param>
    [ReturnsResultCodes(62042)]
    public static Result OutsideUnit<TOwner>(IDataCommand command, string containerName, ILogger<TOwner> logger)
        => command is IQueryCommand { ClaimsRows: true }
            ? Failure.From(QueryClaimLog<TOwner>.OutsideUnit(logger, containerName))
            : Result.Succeeded();

    /// <summary>
    /// For a kind that honours a claim: refuses a claim that joins, stacks, groups or pages, and traces one it will run; a query that
    /// claims nothing passes.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="command">The query to be translated.</param>
    /// <param name="containerName">The container the query reads.</param>
    /// <param name="kind">The connection kind, in the words a trace uses.</param>
    /// <param name="logger">The logger.</param>
    [ReturnsResultCodes(62041)]
    public static Result OneContainer<TOwner>(IQueryCommand command, string containerName, string kind, ILogger<TOwner> logger)
    {
        if (!command.ClaimsRows)
            return Result.Succeeded();

        if (command.Joins.Count > 0 || command.Unions.Count > 0 || command.Aggregation is not null || command.Paging is not null)
            return Failure.From(QueryClaimLog<TOwner>.NotOneContainer(logger, containerName));

        QueryClaimLog<TOwner>.Honoured(logger, containerName, kind);
        return Result.Succeeded();
    }
}

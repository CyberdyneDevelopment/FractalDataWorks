using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Commands.Data.Abstractions.Logging;

/// <summary>MessageLogging for <see cref="QueryClaims"/>: the refusals of a query that claims its rows (FDW-9487).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATAABSTRACTIONS")]
public static partial class QueryClaimLog<T>
{
    /// <summary>
    /// Logs a query that claims its rows sent to a kind of connection whose queries cannot hold rows for a unit of work: refused, because
    /// run as a plain read it would let a second write of the same rows in, which the claim exists to stop.
    /// </summary>
    [MessageLogging(EventId = 62040, Level = LogLevel.Error,
        Message = "A query on container '{containerName}' claims its rows, and a {kind} query cannot hold rows until its unit of work ends, so it is not run",
        ClientMessage = "The query on '{containerName}' claims its rows, and this kind of store ({kind}) cannot hold rows for a unit of work, so it was not run")]
    public static partial IGenericMessage NotHonoured(ILogger<T> logger, string containerName, string kind);

    /// <summary>
    /// Logs a claim that also joins, stacks, groups or pages: refused, because a claim reads one container's rows by a filter and holds
    /// exactly the rows it found.
    /// </summary>
    [MessageLogging(EventId = 62041, Level = LogLevel.Error,
        Message = "A query on container '{containerName}' claims its rows and also joins, stacks, groups or pages them; a claim reads one container by a filter only, so it is not run",
        ClientMessage = "The query on '{containerName}' claims its rows and also joins, stacks, groups or pages them; a claim reads one container by a filter only, so it was not run")]
    public static partial IGenericMessage NotOneContainer(ILogger<T> logger, string containerName);

    /// <summary>
    /// Logs a claim sent to a gateway on its own rather than through an open unit of work: refused, because a claim's lock ends with the
    /// statement's own transaction there, so it would hold nothing for the write that follows it.
    /// </summary>
    [MessageLogging(EventId = 62042, Level = LogLevel.Error,
        Message = "A query on '{containerName}' claims its rows and was sent outside a unit of work; a claim holds rows only until its unit of work ends, so it is not run",
        ClientMessage = "The query on '{containerName}' claims its rows and was sent outside a unit of work, which ends its hold at once, so it was not run")]
    public static partial IGenericMessage OutsideUnit(ILogger<T> logger, string containerName);

    /// <summary>Traces a claim a connection kind honours, before it is run.</summary>
    [MessageLogging(EventId = 11040, Level = LogLevel.Trace,
        Message = "A query on container '{containerName}' claims its rows: a {kind} query holds them until its unit of work ends")]
    public static partial IGenericMessage Honoured(ILogger<T> logger, string containerName, string kind);
}

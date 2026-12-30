using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Logging;

/// <summary>
/// MessageLogging for who a start that names a stored grant acts as (FDW-6144): the refusals of the grant, each with its own number, and the line that says the start acts as a person.
/// The person's own judgment refuses with the RUNPERSON messages.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("GRANTEDRUN")]
public static partial class GrantedRunLog<T>
{
    /// <summary>Logs a start that acts as the person its grant names.</summary>
    [MessageLogging(EventId = 10867, Level = LogLevel.Information,
        Message = "The start of pipeline {pipeline} acts as person {personId} under grant {grantId}")]
    public static partial IGenericMessage ActsAsPerson(ILogger<T> logger, string pipeline, Guid personId, Guid grantId);

    /// <summary>Logs a grant that is not there or could not be read: the reason is the grant service's own message.</summary>
    [MessageLogging(EventId = 70868, Level = LogLevel.Error,
        Message = "Grant {grantId}, named by the start of pipeline {pipeline}, could not be read: {reason}", ClientMessage = "Grant {grantId}, named by the start of pipeline {pipeline}, could not be read")]
    public static partial IGenericMessage GrantNotRead(ILogger<T> logger, Guid grantId, string pipeline, string? reason);

    /// <summary>Logs a start refused because its grant has ended or was revoked.</summary>
    [MessageLogging(EventId = 100869, Level = LogLevel.Error,
        Message = "The start of pipeline {pipeline} is refused: its grant {grantId} {ended}",
        ClientMessage = "The grant this run was started under has ended")]
    public static partial IGenericMessage GrantEnded(ILogger<T> logger, Guid grantId, string pipeline, string ended);

    /// <summary>Logs a start refused because its grant allows less than the run's roles carry.</summary>
    [MessageLogging(EventId = 100870, Level = LogLevel.Error,
        Message = "The start of pipeline {pipeline} is refused: its grant {grantId} does not allow {notAllowed}, which the run's roles carry",
        ClientMessage = "The grant this run was started under does not allow everything its run roles carry")]
    public static partial IGenericMessage GrantNotCovering(ILogger<T> logger, Guid grantId, string pipeline, string notAllowed);
}

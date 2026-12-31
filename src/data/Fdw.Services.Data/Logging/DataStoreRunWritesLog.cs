using Fdw.Messages;
using Fdw.MessageLogging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>Log messages of the judgment of a run's writes of owned paths and containers (FDW-8482).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class DataStoreRunWritesLog<T>
{
    /// <summary>Logs that a run's writes are judged at their owners' scopes.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="pipelineName">The pipeline the run is of.</param>
    /// <param name="userId">The identity the run acts as.</param>
    /// <param name="targetCount">How many containers the run states it writes.</param>
    /// <param name="ownedCount">How many of them an owner's scope covers.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11769, Level = LogLevel.Information,
        Message = "A run of pipeline '{pipelineName}' as '{userId}' writes {targetCount} container(s), of which {ownedCount} are judged at an owner's scope")]
    public static partial IGenericMessage Judging(ILogger<T> logger, string pipelineName, string userId, int targetCount, int ownedCount);
}

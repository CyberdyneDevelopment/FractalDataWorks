using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Endpoints;

/// <summary>
/// MessageLogging definitions for the endpoints that run evaluations on data sets and read their recorded runs.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("QUALITYENDPOINTS")]
public static partial class QualityCheckEndpointLog<T>
{

    /// <summary>Logs that a check did not run because the rows of its data set were not read.</summary>
    // Why Information: the gateway already logged why the read failed, at that failure's own level. This line only
    // records that nothing ran and that the read's own failure is what the caller is answered with.
    [MessageLogging(EventId = 11015, Level = LogLevel.Information,
        Message = "The evaluations of the data set '{dataSetName}' did not run: its rows were not read, and that read's failure is the answer")]
    public static partial IGenericMessage RowsNotRead(ILogger<T> logger, string dataSetName);

    /// <summary>Logs that a check cannot be recorded because the caller has no active tenant to record it under.</summary>
    [MessageLogging(EventId = 20002, Level = LogLevel.Warning,
        Message = "A run is recorded under the caller's active tenant and the caller has none, so nothing was run")]
    public static partial IGenericMessage NoActiveTenant(ILogger<T> logger);

    /// <summary>Logs that the host names no operational store, so no verdict can be kept or read.</summary>
    [MessageLogging(EventId = 60003, Level = LogLevel.Error,
        Message = "The host names no operational store: its PipelineRuns row (hst.PipelineRuns, named for the host) is missing, so no quality execution can be kept or read, and none is guessed")]
    public static partial IGenericMessage ExecutionStoreNotNamed(ILogger<T> logger);

    /// <summary>Logs that a check ran but its verdict was not kept.</summary>
    [MessageLogging(EventId = 20004, Level = LogLevel.Error,
        Message = "Evaluation '{ruleId}' ran but its verdict was not recorded: {reason}")]
    public static partial IGenericMessage ExecutionNotRecorded(ILogger<T> logger, Guid ruleId, string? reason);

    /// <summary>Logs that recorded executions were not read.</summary>
    [MessageLogging(EventId = 20005, Level = LogLevel.Error,
        Message = "The runs of '{subject}' were not read: {reason}")]
    public static partial IGenericMessage ExecutionsNotRead(ILogger<T> logger, string subject, string? reason);

    /// <summary>Logs a request for more runs than the largest page the paging settings give the caller (FDW-7106).</summary>
    [MessageLogging(EventId = 20006, Level = LogLevel.Warning,
        Message = "Take must be given and be from 1 to {maximum}; {take} was asked for")]
    public static partial IGenericMessage TakeOutOfRange(ILogger<T> logger, int maximum, int take);

    /// <summary>Logs a request that asks for no runs, or states no take (FDW-7106).</summary>
    [MessageLogging(EventId = 20007, Level = LogLevel.Warning,
        Message = "Take must be given and be at least 1; {take} was asked for")]
    public static partial IGenericMessage TakeNotPositive(ILogger<T> logger, int take);

    /// <summary>Logs that a verdict was recorded.</summary>
    [MessageLogging(EventId = 11016, Level = LogLevel.Information,
        Message = "Evaluation '{ruleId}' over data set '{dataSetName}' recorded as {outcome}")]
    public static partial IGenericMessage ExecutionRecorded(ILogger<T> logger, Guid ruleId, string dataSetName, string outcome);
}

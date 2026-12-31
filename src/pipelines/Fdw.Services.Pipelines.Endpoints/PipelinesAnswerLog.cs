using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>The coded messages the pipelines endpoints answer a refusal or a fault with: one per reason, each with the client text it shows (FDW-2335).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("PIPELINESANSWERS")]
public static partial class PipelinesAnswerLog<T>
{

    /// <summary>Logs that the request failed: Name exactly one of 'id' or 'name'.</summary>
    [MessageLogging(EventId = 20001, Level = LogLevel.Warning, Message = "Name exactly one of 'id' or 'name'.", ClientMessage = "Name exactly one of 'id' or 'name'.")]
    public static partial IGenericMessage GetPipelineDetailNameExactlyOneOfId(ILogger<T> logger);

    /// <summary>Logs that Script was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30001, Level = LogLevel.Warning, Message = "Script was not found, or is not visible to the caller", ClientMessage = "Script was not found")]
    public static partial IGenericMessage RunScriptNotFound(ILogger<T> logger);

    /// <summary>Logs that the request failed: The run queue is listed for the caller's tenant, and this request carries none..</summary>
    [MessageLogging(EventId = 100001, Level = LogLevel.Warning, Message = "The run queue is listed for the caller's tenant, and this request carries none.", ClientMessage = "The run queue is listed for the caller's tenant, and this request carries none.")]
    public static partial IGenericMessage ListPipelineRunQueueTheRunQueueIsListed(ILogger<T> logger);

    /// <summary>
    /// Logs that the run queue was not listed because the setting that says whether run events reach the hub cannot be read (FDW-5242): the answer always states it,
    /// so it is never taken as off.
    /// </summary>
    [MessageLogging(EventId = 60001, Level = LogLevel.Error,
        Message = "The run queue was not listed: the setting '{setting}' that says whether run events reach the hub cannot be read",
        ClientMessage = "The run queue cannot be listed: the setting '{setting}' is not set on this host")]
    public static partial IGenericMessage ListPipelineRunQueueRelaySettingNotRead(ILogger<T> logger, string setting);

    /// <summary>Logs that the run queue was not listed because the holds on the listed runs' keys could not be read (FDW-8012): the queue never answers as if no key were held.</summary>
    [MessageLogging(EventId = 70001, Level = LogLevel.Error,
        Message = "The run queue was not listed because the holds on the listed runs' keys could not be read.",
        ClientMessage = "The run queue was not listed because the holds on the listed runs' keys could not be read.")]
    public static partial IGenericMessage ListPipelineRunQueueHoldsNotRead(ILogger<T> logger);

    /// <summary>Logs that a request was refused because the persons its answer carries the ids of could not be read (FDW-8022): no person is taken as one the caller cannot see.</summary>
    [MessageLogging(EventId = 70002, Level = LogLevel.Error,
        Message = "The request was refused because the names of the persons in the answer could not be read.",
        ClientMessage = "The request was refused because the names of the persons in the answer could not be read.")]
    public static partial IGenericMessage PersonNamesNotRead(ILogger<T> logger);

    /// <summary>Logs that the run history was refused because the caller reaches no tenant's runs (FDW-9209): a caller with no tenant is refused, never answered every tenant's runs and never an empty list.</summary>
    [MessageLogging(EventId = 100014, Level = LogLevel.Warning,
        Message = "The run history is read by a caller that reaches no tenant's runs.",
        ClientMessage = "The run history is read for the tenant the caller acts in, and this request carries none.")]
    public static partial IGenericMessage RunHistoryCallerReachesNoTenant(ILogger<T> logger);

    /// <summary>Logs that Describing a graph answered a success and no value.</summary>
    [MessageLogging(EventId = 90001, Level = LogLevel.Error, Message = "Describing a graph answered a success and no value", ClientMessage = "The graph could not be described")]
    public static partial IGenericMessage DescribeGraphDescribeReturnedNothing(ILogger<T> logger);
}

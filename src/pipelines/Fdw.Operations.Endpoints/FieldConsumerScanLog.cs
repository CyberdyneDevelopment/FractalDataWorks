using Fdw.Messages;
using Fdw.MessageLogging;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints;

/// <summary>MessageLogging for <see cref="FieldConsumerScanner"/> (API-173).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ENDPOINTS3")]
internal static partial class FieldConsumerScanLog<T>
{
    /// <summary>Logs how many consumers were found for a data set's fields.</summary>
    [MessageLogging(EventId = 11590, Level = LogLevel.Debug, Message = "Found {consumerCount} consumer(s) across {fieldCount} field(s) of data set '{dataSetName}'")]
    internal static partial IGenericMessage Scanned(ILogger<T> logger, string dataSetName, int fieldCount, int consumerCount);

    /// <summary>Logs a graph pipeline that reads a data set but whose fields could not be followed to a destination (FDW-2157).</summary>
    [MessageLogging(EventId = 11591, Level = LogLevel.Debug, Message = "Pipeline '{pipelineName}' reads data set '{dataSetName}' and its fields could not be followed: {reason}")]
    internal static partial IGenericMessage PipelineNotFollowed(ILogger<T> logger, string pipelineName, string dataSetName, string? reason);

    /// <summary>Logs that consumers could not be determined.</summary>
    [MessageLogging(EventId = 71590, Level = LogLevel.Error, Message = "The consumers of data set '{dataSetName}' fields could not be determined")]
    internal static partial IGenericMessage ScanFailed(ILogger<T> logger, string dataSetName);
}

using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints;

/// <summary>
/// MessageLogging for DataflowGraphConfigurationProvider gateway operations.
/// EventId range: 7433-7436
/// </summary>
[MessageLoggingTypeCode("ENDPOINTS3")]
internal static partial class DataflowGraphConfigurationProviderLog
{
    [MessageLogging(EventId = 11014, Level = LogLevel.Trace, Message = "Loading dataflow graph data (dataSets, dataStores, sources)", TypeCode = new[] { 'D', 'A', 'T', 'A', 'F', 'L', 'O', 'W', 'G', 'R', 'A', 'P', 'H' })]
    public static partial IGenericMessage LoadTrace(ILogger logger);

    [MessageLogging(EventId = 11015, Level = LogLevel.Information, Message = "Dataflow graph data loaded: {dataSetCount} dataSets, {dataStoreCount} dataStores, {sourceCount} sources", TypeCode = new[] { 'D', 'A', 'T', 'A', 'F', 'L', 'O', 'W', 'G', 'R', 'A', 'P', 'H' })]
    public static partial IGenericMessage Loaded(ILogger logger, int dataSetCount, int dataStoreCount, int sourceCount);

    [MessageLogging(EventId = 11037, Level = LogLevel.Information, Message = "Dataflow graph scoped to pipelines: {pipelineCount} pipelines reach {reachableDataSetCount} of {dataSetCount} data sets")]
    public static partial IGenericMessage Scoped(ILogger logger, int pipelineCount, int reachableDataSetCount, int dataSetCount);

    [MessageLogging(EventId = 31002, Level = LogLevel.Warning, Message = "Pipeline '{pipelineName}' not found — returning 404", TypeCode = new[] { 'D', 'A', 'T', 'A', 'F', 'L', 'O', 'W', 'G', 'R', 'A', 'P', 'H' })]
    public static partial IGenericMessage PipelineNotFound(ILogger logger, string pipelineName);

    [MessageLogging(EventId = 91001, Level = LogLevel.Error, Message = "Failed to load pipeline list for filter check")]
    public static partial IGenericMessage PipelineFilterCheckFailed(ILogger logger, Exception ex);

    [MessageLogging(EventId = 91002, Level = LogLevel.Error, Message = "Configuration gateway '{dataStoreName}' is unavailable")]
    public static partial IGenericMessage GatewayUnavailable(ILogger logger, string dataStoreName);
}

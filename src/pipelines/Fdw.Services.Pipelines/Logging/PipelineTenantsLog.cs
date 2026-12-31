using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Logging;

/// <summary>Messages of the read of the tenant a pipeline belongs to (FDW-8428). EventIds 30832, 91007, 91008.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("PIPELINES")]
public static partial class PipelineTenantsLog<T>
{
    /// <summary>Logs that the caller's view of the store holds no current row of the pipeline.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="pipelineId">The pipeline.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 30832, Level = LogLevel.Warning,
        Message = "The tenant of pipeline '{pipelineId}' was asked for, and the caller's view of the store holds no current row of it",
        ClientMessage = "The pipeline was not found")]
    public static partial IGenericMessage PipelineNotFound(ILogger<T> logger, Guid pipelineId);

    /// <summary>Logs that the current row of the pipeline states no tenant.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="pipelineId">The pipeline.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 91007, Level = LogLevel.Error,
        Message = "The current row of pipeline '{pipelineId}' states no tenant, so the tenant the pipeline belongs to is not known; none is assumed for it", ClientMessage = "The current row of pipeline '{pipelineId}' states no tenant, so the tenant the pipeline belongs to is not known; none is assumed for it")]
    public static partial IGenericMessage PipelineStatesNoTenant(ILogger<T> logger, Guid pipelineId);

    /// <summary>Logs that the tenant column of the pipeline's row holds something that is not an identifier.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="pipelineId">The pipeline.</param>
    /// <param name="reason">What was read.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 91008, Level = LogLevel.Error,
        Message = "The tenant of pipeline '{pipelineId}' could not be read: {reason}", ClientMessage = "The tenant of pipeline '{pipelineId}' could not be read")]
    public static partial IGenericMessage PipelineTenantUnreadable(ILogger<T> logger, Guid pipelineId, string reason);
}

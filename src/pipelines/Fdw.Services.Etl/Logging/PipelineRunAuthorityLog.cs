using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Logging;

/// <summary>
/// MessageLogging for the judgment of what a run reaches when it starts (<c>PipelineRunAuthority</c>): the faults that are no refusal, an expansion of the run roles or a read of the run's
/// tenant that gave nothing to judge with. EventId range: 91000 to 91002.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ENDPOINTS9")]
public static partial class PipelineRunAuthorityLog<T>
{
    /// <summary>Logs a run-role expansion that failed without saying why, so no reason can be given to the caller.</summary>
    [MessageLogging(EventId = 91000, Level = LogLevel.Error,
        Message = "Expanding the run roles {roles} of pipeline '{pipelineName}' failed and gave no reason", ClientMessage = "Expanding the run roles {roles} of pipeline '{pipelineName}' failed and gave no reason")]
    public static partial IGenericMessage RunRolesExpansionUnexplained(ILogger<T> logger, string pipelineName, string roles);

    /// <summary>Logs a run-role expansion that reported success but returned no roles.</summary>
    [MessageLogging(EventId = 91001, Level = LogLevel.Error,
        Message = "Expanding the run roles {roles} of pipeline '{pipelineName}' succeeded but returned nothing", ClientMessage = "Expanding the run roles {roles} of pipeline '{pipelineName}' succeeded but returned nothing")]
    public static partial IGenericMessage RunRolesExpansionEmpty(ILogger<T> logger, string pipelineName, string roles);

    /// <summary>Logs a tenant read that reported success but returned nothing, so the identity of a run could not be made (FDW-8482).</summary>
    [MessageLogging(EventId = 91002, Level = LogLevel.Error,
        Message = "The tenant {tenantId} of a run of pipeline '{pipelineName}' was read as nothing", ClientMessage = "The tenant {tenantId} of a run of pipeline '{pipelineName}' was read as nothing")]
    public static partial IGenericMessage RunTenantNotRead(ILogger<T> logger, Guid tenantId, string pipelineName);
}

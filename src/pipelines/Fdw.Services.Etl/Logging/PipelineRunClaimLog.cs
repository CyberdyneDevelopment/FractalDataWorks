using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Logging;

/// <summary>
/// MessageLogging for the durable claim of a pipeline run (FDW-6629): the keys a run claims, the lease its holder fences itself with, the four settings and the answers of the claim procedures.
/// Every refusal is logged and returned in the failure result, and none is completed with a guess.
/// EventId range: 60860-60882, 60891, 60894; the refusals a caller meets through the hold routes carry the number of the category whose HTTP status fits them (the number divided by 10000 picks the status): 20876, 20879, 20880 and 20881 answer 400, 30875 answers 404, 40874 answers 409, 50878 answers 401.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("PIPELINERUNCLAIM")]
public static partial class PipelineRunClaimLog<T>
{
    /// <summary>Logs a claim setting that is not set or not usable.</summary>
    [MessageLogging(EventId = 60860, Level = LogLevel.Error,
        Message = "The claim setting {setting} is not usable: {reason}. The claim service does not start, and no number is assumed", ClientMessage = "The claim setting {setting} is not usable. The claim service does not start, and no number is assumed")]
    public static partial IGenericMessage SettingNotUsable(ILogger<T> logger, string setting, string reason);

    /// <summary>Logs a stated key that has no text.</summary>
    [MessageLogging(EventId = 60861, Level = LogLevel.Error, Message = "A stated claim key has no text: the pipeline's template expanded to nothing, so the run claims no key it can name", ClientMessage = "A stated claim key has no text: the pipeline's template expanded to nothing, so the run claims no key it can name")]
    public static partial IGenericMessage StatedKeyTextMissing(ILogger<T> logger);

    /// <summary>Logs a stated key built for no tenant.</summary>
    [MessageLogging(EventId = 60862, Level = LogLevel.Error, Message = "A stated claim key is built for no tenant: a stated key always begins with the tenant's id, so it cannot be built without one", ClientMessage = "A stated claim key is built for no tenant: a stated key always begins with the tenant's id, so it cannot be built without one")]
    public static partial IGenericMessage TenantMissing(ILogger<T> logger);

    /// <summary>Logs a cap below one.</summary>
    [MessageLogging(EventId = 60864, Level = LogLevel.Error, Message = "The cap of a pipeline is {cap}: it is at least 1, or no run of the pipeline could be claimed", ClientMessage = "The cap of a pipeline is {cap}: it is at least 1, or no run of the pipeline could be claimed")]
    public static partial IGenericMessage CapNotPositive(ILogger<T> logger, int cap);

    /// <summary>Logs a claim call made by a host that names no operational connection.</summary>
    [MessageLogging(EventId = 60865, Level = LogLevel.Error,
        Message = "The host names no operational store, so {operation} cannot reach the claim table: its PipelineRuns row (hst.PipelineRuns, named for the host) is missing", ClientMessage = "The host names no operational store, so {operation} cannot reach the claim table: its PipelineRuns row (hst.PipelineRuns, named for the host) is missing")]
    public static partial IGenericMessage OperationalConnectionNotNamed(ILogger<T> logger, string operation);

    /// <summary>Logs a procedure that answered no state for the run.</summary>
    [MessageLogging(EventId = 60866, Level = LogLevel.Error, Message = "{procedure} answered no state for run {executionId}, so the run is not assumed claimed", ClientMessage = "{procedure} answered no state for run {executionId}, so the run is not assumed claimed")]
    public static partial IGenericMessage ProcedureAnsweredNoState(ILogger<T> logger, string procedure, Guid executionId);

    /// <summary>Logs a procedure that answered a state the engine does not know.</summary>
    [MessageLogging(EventId = 60867, Level = LogLevel.Error, Message = "{procedure} answered the state '{state}' for run {executionId}: only Claimed and Waiting are answered, so the run is not assumed claimed", ClientMessage = "{procedure} answered the state '{state}' for run {executionId}: only Claimed and Waiting are answered, so the run is not assumed claimed")]
    public static partial IGenericMessage ProcedureAnsweredUnknownState(ILogger<T> logger, string procedure, Guid executionId, string state);

    /// <summary>Logs a lease that has passed before the next step.</summary>
    [MessageLogging(EventId = 60868, Level = LogLevel.Error,
        Message = "The claim's lease of {lease} has passed without a renewal, so the run may no longer hold its claim and stops before its next step", ClientMessage = "The claim's lease of {lease} has passed without a renewal, so the run may no longer hold its claim and stops before its next step")]
    public static partial IGenericMessage LeaseLapsed(ILogger<T> logger, TimeSpan lease);

    /// <summary>Logs an answer of a procedure that cannot be read.</summary>
    [MessageLogging(EventId = 60869, Level = LogLevel.Error, Message = "{procedure} answered a row whose column {column} cannot be read: {reason}", ClientMessage = "{procedure} answered a row whose column {column} cannot be read")]
    public static partial IGenericMessage AnswerNotReadable(ILogger<T> logger, string procedure, string column, string reason);

    /// <summary>A host registers no settings service, so the four settings of the durable claim cannot be read when it starts (FDW-6939, FDW-9102).</summary>
    [MessageLogging(EventId = 60870, Level = LogLevel.Error, Message = "The host registers no settings service, so the settings of the durable claim of runs cannot be read and the host does not start", ClientMessage = "The host registers no settings service, so the settings of the durable claim of runs cannot be read and the host does not start")]
    public static partial IGenericMessage SettingsNotRegistered(ILogger<T> logger);

    /// <summary>The numbers of the durable claim are asked for before the host has started and read them (FDW-9102).</summary>
    [MessageLogging(EventId = 60891, Level = LogLevel.Error, Message = "The settings of the durable claim of runs are asked for before the host has started, and they are read when it starts, so no number is assumed", ClientMessage = "The settings of the durable claim of runs are asked for before the host has started, and they are read when it starts, so no number is assumed")]
    public static partial IGenericMessage SettingsNotRead(ILogger<T> logger);

    /// <summary>A run with no tenant cannot be claimed: the claim rows state the tenant, and none is assumed for it (FDW-6939).</summary>
    [MessageLogging(EventId = 60871, Level = LogLevel.Error, Message = "Run {executionId} states no tenant, so its claim cannot be made and none is assumed for it", ClientMessage = "Run {executionId} states no tenant, so its claim cannot be made and none is assumed for it")]
    public static partial IGenericMessage RunHasNoTenant(ILogger<T> logger, Guid executionId);

    /// <summary>A placeholder of a pipeline's claim key template names a parameter the run did not state, or states with no text; nothing completes it (FDW-6939).</summary>
    [MessageLogging(EventId = 60872, Level = LogLevel.Error, Message = "The claim key of the pipeline names the parameter {parameter}, and the run states no text for it, so the key is not made and none is assumed for it", ClientMessage = "The claim key of the pipeline names the parameter {parameter}, and the run states no text for it, so the key is not made and none is assumed for it")]
    public static partial IGenericMessage TemplateParameterHasNoValue(ILogger<T> logger, string parameter);

    /// <summary>A claim key template has a placeholder that is not closed or names nothing (FDW-6939).</summary>
    [MessageLogging(EventId = 60873, Level = LogLevel.Error, Message = "The claim key template '{template}' has a placeholder that is not closed or names no parameter", ClientMessage = "The claim key template '{template}' has a placeholder that is not closed or names no parameter")]
    public static partial IGenericMessage TemplateMalformed(ILogger<T> logger, string template);

    /// <summary>A place on a key that is held: the hold stands and the refusal names who holds it (FDW-6939).</summary>
    [MessageLogging(EventId = 40874, Level = LogLevel.Error, Message = "The key {key} is already held by {heldBy} since {heldAt}, who gave the reason: {reason}; the hold stands and a second one is not placed", ClientMessage = "The key {key} is already held by {heldBy} since {heldAt}; the hold stands and a second one is not placed")]
    public static partial IGenericMessage KeyAlreadyHeld(ILogger<T> logger, string key, Guid heldBy, string heldAt, string reason);

    /// <summary>A release of a key that is not held (FDW-6939).</summary>
    [MessageLogging(EventId = 30875, Level = LogLevel.Error, Message = "The key {key} is not held, so there is no hold to release", ClientMessage = "The key {key} is not held, so there is no hold to release")]
    public static partial IGenericMessage KeyNotHeld(ILogger<T> logger, string key);

    /// <summary>A hold is released, and whose the runs it promoted are could not be read, so the answer lists none of them.</summary>
    [MessageLogging(EventId = 60894, Level = LogLevel.Warning, Message = "The hold on the key {key} is released and {count} runs were promoted; whose they are could not be read, so none is listed: {reason}",
        ClientMessage = "The hold on the key {key} is released and {count} runs were promoted; whose they are could not be read, so none is listed")]
    public static partial IGenericMessage PromotedRunsNotListed(ILogger<T> logger, string key, int count, string reason);

    /// <summary>A hold with no reason: the reason is stated, never assumed (FDW-6939).</summary>
    [MessageLogging(EventId = 20876, Level = LogLevel.Error, Message = "The hold on the key {key} states no reason, so it is not placed and none is assumed for it", ClientMessage = "The hold on the key {key} states no reason, so it is not placed and none is assumed for it")]
    public static partial IGenericMessage HoldReasonMissing(ILogger<T> logger, string key);

    /// <summary>The renewal of a run's claim ended because the hold was disposed or handed back (FDW-6939).</summary>
    [MessageLogging(EventId = 60877, Level = LogLevel.Debug, Message = "The renewal of the claim of run {executionId} has ended")]
    public static partial IGenericMessage RenewalEnded(ILogger<T> logger, Guid executionId, Exception exception);

    /// <summary>A hold placed or released by a caller that is no person (not signed in, or a system or tenant-run context): who holds a key is a fact about a person (FDW-6939).</summary>
    [MessageLogging(EventId = 50878, Level = LogLevel.Error, Message = "The caller of the hold on a key is not a signed-in person, so the hold is not placed or released", ClientMessage = "The caller of the hold on a key is not a signed-in person, so the hold is not placed or released")]
    public static partial IGenericMessage HoldCallerIsNoPerson(ILogger<T> logger);

    /// <summary>A hold placed or released by a caller that acts in no tenant: a hold is for the tenant of the caller and none is assumed (FDW-6939).</summary>
    [MessageLogging(EventId = 20879, Level = LogLevel.Error, Message = "The caller of the hold on a key acts in no tenant, so the hold is not placed or released and no tenant is assumed", ClientMessage = "The caller of the hold on a key acts in no tenant, so the hold is not placed or released and no tenant is assumed")]
    public static partial IGenericMessage HoldCallerHasNoTenant(ILogger<T> logger);

    /// <summary>A list of the held keys asked by a caller that acts in no tenant: the holds listed are the caller's tenant's and none is assumed (FDW-8012).</summary>
    [MessageLogging(EventId = 20880, Level = LogLevel.Error, Message = "The caller of the list of held keys acts in no tenant, so no hold is listed and no tenant is assumed", ClientMessage = "The caller of the list of held keys acts in no tenant, so no hold is listed and no tenant is assumed")]
    public static partial IGenericMessage HoldsCallerHasNoTenant(ILogger<T> logger);

    /// <summary>The read of the held keys answered nothing that can be used (FDW-8012).</summary>
    [MessageLogging(EventId = 60881, Level = LogLevel.Error, Message = "The held keys could not be read: {reason}", ClientMessage = "The held keys could not be read")]
    public static partial IGenericMessage HoldsNotRead(ILogger<T> logger, string reason);

    /// <summary>A stored claim key of a tenant that does not begin with the tenant's id, so the key it holds cannot be told (FDW-8012).</summary>
    [MessageLogging(EventId = 60882, Level = LogLevel.Error, Message = "The stored claim key '{claimKey}' of tenant {tenantId} does not begin with the tenant's id, so the key it holds cannot be told and is not assumed", ClientMessage = "The stored claim key '{claimKey}' of tenant {tenantId} does not begin with the tenant's id, so the key it holds cannot be told and is not assumed")]
    public static partial IGenericMessage StoredKeyNotTenants(ILogger<T> logger, string claimKey, Guid tenantId);

    /// <summary>A hold whose reason is longer than the column that holds it: it would be cut and the person's words lost, so the hold is refused (FDW-8052).</summary>
    [MessageLogging(EventId = 20881, Level = LogLevel.Error,
        Message = "A hold's reason of {length} characters is refused, so the hold is not placed: a reason holds at most {limit}",
        ClientMessage = "A hold's reason of {length} characters is refused, so the hold is not placed: a reason holds at most {limit}")]
    public static partial IGenericMessage HoldReasonTooLong(ILogger<T> logger, int length, int limit);
}

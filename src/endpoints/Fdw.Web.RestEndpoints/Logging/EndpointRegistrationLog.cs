using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.RestEndpoints.EndpointTypeOptions;

/// <summary>
/// What each endpoint and group put into the container, as the collect runs.
/// </summary>
/// <remarks>
/// The point of declaring endpoints rather than scanning for them is being able to answer "what got
/// registered, by whom" without attaching a debugger. Naming the endpoint is only half that answer:
/// the useful half is what it CONTRIBUTED, because an endpoint that registers a validator and one
/// that registers nothing look identical otherwise.
///
/// The count is the service-descriptor delta measured across the call, so it reports what actually
/// reached the container rather than what the body meant to add.
/// </remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ENDPOINTREG")]
public static partial class EndpointRegistrationLog<T>
{
    /// <summary>Logged for what a group registered in its own body, before its endpoints run.</summary>
    [MessageLogging(
        EventId = 11308,
        Level = LogLevel.Information,
        Message = "[{groupName}] group registered {serviceCount} service(s) of its own, then {endpointCount} endpoint(s)")]
    public static partial IGenericMessage GroupRegistered(
        ILogger<T> logger,
        string groupName,
        int serviceCount,
        int endpointCount);

    /// <summary>Logged for what each endpoint registered.</summary>
    [MessageLogging(
        EventId = 11309,
        Level = LogLevel.Information,
        Message = "[{groupName}] {endpointName} registered {serviceCount} service(s) — {endpointType}")]
    public static partial IGenericMessage EndpointRegistered(
        ILogger<T> logger,
        string groupName,
        string endpointName,
        int serviceCount,
        string endpointType);

    /// <summary>Logged for each endpoint the collect passes over.</summary>
    [MessageLogging(
        EventId = 11310,
        Level = LogLevel.Information,
        Message = "[{groupName}] SKIPPED {endpointName} — SkipRegistration is set on the endpoint")]
    public static partial IGenericMessage EndpointSkipped(ILogger<T> logger, string groupName, string endpointName);

    /// <summary>Logged when a whole group is passed over.</summary>
    [MessageLogging(
        EventId = 11311,
        Level = LogLevel.Information,
        Message = "[{groupName}] SKIPPED entirely — SkipRegistration is set on the group")]
    public static partial IGenericMessage GroupSkipped(ILogger<T> logger, string groupName);

    /// <summary>Logged when a host claims a group's phase to run itself, later.</summary>
    /// <remarks>Distinct from SKIPPED: a deferred phase is still going to run, at a position the
    /// host chose. Reading one as the other turns "runs later" into "never ran" at a glance.</remarks>
    [MessageLogging(
        EventId = 11312,
        Level = LogLevel.Information,
        Message = "[{groupName}] DEFERRED {phase} — the host claimed this phase and will run it itself")]
    public static partial IGenericMessage GroupDeferred(ILogger<T> logger, string groupName, string phase);

    /// <summary>Logged when the registration chain completes having declared no endpoint at all.</summary>
    [MessageLogging(
        EventId = 91014,
        Level = LogLevel.Error,
        Message = "No endpoint declared itself. Every group registered without contributing an endpoint type, so there is nothing to hand FastEndpoints.")]
    public static partial IGenericMessage NoEndpointsDeclared(ILogger<T> logger);

    // ── OpenAPI document processors ─────────────────────────────────────────────────────────────

    /// <summary>Logged as each document processor is attached to the OpenAPI document settings.</summary>
    [MessageLogging(
        EventId = 11020,
        Level = LogLevel.Trace,
        Message = "OpenAPI document processor '{processorType}' attached to document '{documentName}'")]
    public static partial IGenericMessage OpenApiProcessorAttached(ILogger<T> logger, string processorType, string documentName);

    /// <summary>Logged once the Register phase has attached every document processor.</summary>
    [MessageLogging(
        EventId = 11021,
        Level = LogLevel.Debug,
        Message = "OpenAPI document '{documentName}' registered with {count} document processor(s): [{processorTypes}]")]
    public static partial IGenericMessage OpenApiProcessorsRegistered(ILogger<T> logger, string documentName, int count, string processorTypes);

    /// <summary>Logs a host that declares no endpoint groups at all.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="phase">The phase being skipped.</param>
    /// <returns>The message.</returns>
    [MessageLogging(
        EventId = 11023,
        Level = LogLevel.Debug,
        Message = "No endpoint groups joined; this host serves no REST endpoints, so FastEndpoints {phase} is skipped")]
    public static partial IGenericMessage NoEndpointGroups(ILogger<T> logger, string phase);

    /// <summary>Logs how many groups joined, before any is registered.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="groupCount">How many groups joined EndpointGroups.</param>
    /// <returns>The message.</returns>
    [MessageLogging(
        EventId = 11024,
        Level = LogLevel.Trace,
        Message = "Endpoint registration starting over {groupCount} joined group(s)")]
    public static partial IGenericMessage EndpointGroupsJoined(ILogger<T> logger, int groupCount);

    /// <summary>Logs a single group about to register.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="group">The group type name.</param>
    /// <param name="memberCount">How many options the group holds.</param>
    /// <returns>The message.</returns>
    [MessageLogging(
        EventId = 11025,
        Level = LogLevel.Trace,
        Message = "Registering endpoint group {group} holding {memberCount} option(s)")]
    public static partial IGenericMessage EndpointGroupRegistering(ILogger<T> logger, string group, int memberCount);

    /// <summary>Logs what a group actually contributed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="group">The group type name.</param>
    /// <param name="contributed">How many endpoint types it added.</param>
    /// <param name="runningTotal">Declared endpoints after this group.</param>
    /// <returns>The message.</returns>
    [MessageLogging(
        EventId = 11026,
        Level = LogLevel.Debug,
        Message = "Endpoint group {group} contributed {contributed} endpoint type(s); {runningTotal} declared so far")]
    public static partial IGenericMessage EndpointGroupContributed(ILogger<T> logger, string group, int contributed, int runningTotal);

    /// <summary>Logs each middleware this collection adds to the request pipeline, in the order it adds it.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="ordinal">The position of this call within the sequence.</param>
    /// <param name="middleware">The middleware being added.</param>
    /// <param name="reason">Why it sits at this position.</param>
    [MessageLogging(EventId = 11027, Level = LogLevel.Debug,
        Message = "Request pipeline [{ordinal}]: {middleware} — {reason}")]
    public static partial IGenericMessage PipelineMiddlewareAdded(ILogger<T> logger, int ordinal, string middleware, string reason);

    /// <summary>Logs the composed request pipeline once the collection has added every part of it.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="sequence">The middleware added, in order.</param>
    [MessageLogging(EventId = 11313, Level = LogLevel.Information,
        Message = "Request pipeline composed by the Endpoints collection: {sequence}")]
    public static partial IGenericMessage PipelineComposed(ILogger<T> logger, string sequence);

    /// <summary>Logs the endpoint conventions applied to the FastEndpoints configuration.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="ordinal">The position of this setting within the conventions.</param>
    /// <param name="setting">The configuration property being set.</param>
    /// <param name="value">The value it is set to.</param>
    /// <param name="reason">Why it is set to that.</param>
    [MessageLogging(EventId = 11028, Level = LogLevel.Debug,
        Message = "Endpoint convention [{ordinal}]: {setting} = {value} — {reason}")]
    public static partial IGenericMessage EndpointConventionApplied(ILogger<T> logger, int ordinal, string setting, string value, string reason);

    /// <summary>Logs the single global attachment of the permission pre-processor.</summary>
    /// <param name="logger">The logger.</param>
    [MessageLogging(EventId = 11029, Level = LogLevel.Debug,
        Message = "PermissionClaimsPreProcessor attached globally — every endpoint's Policies(resource:action) is checked, however the endpoint was declared")]
    public static partial IGenericMessage PermissionPreProcessorAttached(ILogger<T> logger);

    /// <summary>Logs how many request validators the collection handed to FastEndpoints, and from how many assemblies.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="validatorCount">How many validator types were registered.</param>
    /// <param name="assemblyCount">How many assemblies were searched: those of the declared endpoints and of their base types.</param>
    [MessageLogging(EventId = 11307, Level = LogLevel.Debug,
        Message = "Registered {validatorCount} request validator(s) from {assemblyCount} assembly(ies) of the declared endpoints and their base types")]
    public static partial IGenericMessage ValidatorsRegistered(ILogger<T> logger, int validatorCount, int assemblyCount);
}

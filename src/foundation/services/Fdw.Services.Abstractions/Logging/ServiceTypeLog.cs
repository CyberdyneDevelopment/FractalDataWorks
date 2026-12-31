using System;
using Microsoft.Extensions.Logging;
using Fdw.Messages;
using Fdw.MessageLogging;

namespace Fdw.ServiceTypes.Logging;

/// <summary>
/// Static logger class for ServiceType registration operations.
/// Uses MessageLogging source generator for high-performance structured logging.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ABSTRACTIONS3")]
public static partial class ServiceTypeLog<T>
{
    // ═══════════════════════════════════════════════════════════════════════════
    // Collection-Level Events (8001-8020)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs when Register starts for a collection.
    /// </summary>
    [MessageLogging(
        EventId = 11011,
        Level = LogLevel.Information,
        Message = "[{collectionName}] Starting Register with {count} service type(s)")]
    public static partial IGenericMessage RegisterStarting(
        ILogger<T> logger,
        string collectionName,
        int count);

    /// <summary>
    /// Logs when Register completes for a collection.
    /// </summary>
    [MessageLogging(
        EventId = 11012,
        Level = LogLevel.Information,
        Message = "[{collectionName}] Completed Register - {count} service type(s) registered")]
    public static partial IGenericMessage RegisterCompleted(
        ILogger<T> logger,
        string collectionName,
        int count);

    /// <summary>
    /// Logs when Configure starts for a collection.
    /// </summary>
    [MessageLogging(
        EventId = 11013,
        Level = LogLevel.Information,
        Message = "[{collectionName}] Starting Configure with {count} service type(s)")]
    public static partial IGenericMessage ConfigureStarting(
        ILogger<T> logger,
        string collectionName,
        int count);

    /// <summary>
    /// Logs when Configure completes for a collection.
    /// </summary>
    [MessageLogging(
        EventId = 11014,
        Level = LogLevel.Information,
        Message = "[{collectionName}] Completed Configure - {count} service type(s) configured")]
    public static partial IGenericMessage ConfigureCompleted(
        ILogger<T> logger,
        string collectionName,
        int count);

    /// <summary>
    /// Logs when Initialize starts for a collection.
    /// </summary>
    [MessageLogging(
        EventId = 11015,
        Level = LogLevel.Information,
        Message = "[{collectionName}] Starting Initialize with {count} service type(s)")]
    public static partial IGenericMessage InitializeStarting(
        ILogger<T> logger,
        string collectionName,
        int count);

    /// <summary>
    /// Logs when Initialize completes for a collection.
    /// </summary>
    [MessageLogging(
        EventId = 11016,
        Level = LogLevel.Information,
        Message = "[{collectionName}] Completed Initialize - {count} factory(s) initialized")]
    public static partial IGenericMessage InitializeCompleted(
        ILogger<T> logger,
        string collectionName,
        int count);

    /// <summary>
    /// Logs when a ServiceType is registered via RegisterMember.
    /// </summary>
    [MessageLogging(
        EventId = 11017,
        Level = LogLevel.Debug,
        Message = "[{collectionName}] RegisterMember called for '{serviceTypeName}' (pending count: {pendingCount})")]
    public static partial IGenericMessage RegisterMemberCalled(
        ILogger<T> logger,
        string collectionName,
        string serviceTypeName,
        int pendingCount);

    /// <summary>
    /// Logs when the collection freezes.
    /// </summary>
    [MessageLogging(
        EventId = 11018,
        Level = LogLevel.Debug,
        Message = "[{collectionName}] Collection freezing with {count} service type(s)")]
    public static partial IGenericMessage CollectionFreezing(
        ILogger<T> logger,
        string collectionName,
        int count);

    /// <summary>
    /// Logs when the collection has been frozen.
    /// </summary>
    [MessageLogging(
        EventId = 11019,
        Level = LogLevel.Information,
        Message = "[{collectionName}] Collection frozen with {count} service type(s): {typeNames}")]
    public static partial IGenericMessage CollectionFrozen(
        ILogger<T> logger,
        string collectionName,
        int count,
        string typeNames);

    /// <summary>
    /// Logs when RegisterMember is rejected because collection is frozen.
    /// </summary>
    [MessageLogging(
        EventId = 41000,
        Level = LogLevel.Warning,
        Message = "[{collectionName}] RegisterMember rejected for '{serviceTypeName}' - collection is frozen")]
    public static partial IGenericMessage RegisterMemberRejected(
        ILogger<T> logger,
        string collectionName,
        string serviceTypeName);

    /// <summary>
    /// Logs when a duplicate ServiceType is skipped during registration.
    /// </summary>
    [MessageLogging(
        EventId = 11020,
        Level = LogLevel.Debug,
        Message = "[{collectionName}] Skipping duplicate registration for '{serviceTypeName}'")]
    public static partial IGenericMessage DuplicateRegistrationSkipped(
        ILogger<T> logger,
        string collectionName,
        string serviceTypeName);

    // ═══════════════════════════════════════════════════════════════════════════
    // Type-Level Events (8021-8040)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs when registering required services for a ServiceType.
    /// </summary>
    [MessageLogging(
        EventId = 11021,
        Level = LogLevel.Debug,
        Message = "[{serviceTypeName}] Registering required services")]
    public static partial IGenericMessage RegisteringRequiredServices(
        ILogger<T> logger,
        string serviceTypeName);

    /// <summary>
    /// Logs when required services registration completes.
    /// </summary>
    [MessageLogging(
        EventId = 11022,
        Level = LogLevel.Information,
        Message = "[{serviceTypeName}] Registered required services (factory: {factoryTypeName})")]
    public static partial IGenericMessage RequiredServicesRegistered(
        ILogger<T> logger,
        string serviceTypeName,
        string factoryTypeName);

    /// <summary>
    /// Logs when configuring a ServiceType.
    /// </summary>
    [MessageLogging(
        EventId = 11023,
        Level = LogLevel.Debug,
        Message = "[{serviceTypeName}] Configuring from section '{sectionName}'")]
    public static partial IGenericMessage ConfiguringServiceType(
        ILogger<T> logger,
        string serviceTypeName,
        string sectionName);

    /// <summary>
    /// Logs when ServiceType configuration completes.
    /// </summary>
    [MessageLogging(
        EventId = 11024,
        Level = LogLevel.Information,
        Message = "[{serviceTypeName}] Configuration bound from section '{sectionName}'")]
    public static partial IGenericMessage ServiceTypeConfigured(
        ILogger<T> logger,
        string serviceTypeName,
        string sectionName);

    /// <summary>
    /// Logs when registering a factory with the provider.
    /// </summary>
    [MessageLogging(
        EventId = 11025,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] Registering '{serviceTypeName}' factory with {providerTypeName}")]
    public static partial IGenericMessage RegisteringFactory(
        ILogger<T> logger,
        string collectionName,
        string serviceTypeName,
        string providerTypeName);

    /// <summary>
    /// Logs when factory registration completes.
    /// </summary>
    [MessageLogging(
        EventId = 11026,
        Level = LogLevel.Information,
        Message = "[{collectionName}] Registered '{serviceTypeName}' - factory: {factoryTypeName}")]
    public static partial IGenericMessage FactoryRegistered(
        ILogger<T> logger,
        string collectionName,
        string serviceTypeName,
        string factoryTypeName);

    // ═══════════════════════════════════════════════════════════════════════════
    // Error Events (8041-8060)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs when service registration fails.
    /// </summary>
    [MessageLogging(
        EventId = 61000,
        Level = LogLevel.Error,
        Message = "[{serviceTypeName}] Failed to register required services: {error}",
        TypeCode = new[] { 'S', 'E', 'R', 'V', 'I', 'C', 'E', 'T', 'Y', 'P', 'E' })]
    public static partial IGenericMessage RegistrationFailed(
        ILogger<T> logger,
        string serviceTypeName,
        string error);

    /// <summary>
    /// Logs when service registration throws an exception.
    /// </summary>
    [MessageLogging(
        EventId = 61001,
        Level = LogLevel.Error,
        Message = "[{serviceTypeName}] Exception during service registration")]
    public static partial IGenericMessage RegistrationException(
        ILogger<T> logger,
        Exception exception,
        string serviceTypeName);

    /// <summary>
    /// Logs when configuration binding fails.
    /// </summary>
    [MessageLogging(
        EventId = 61002,
        Level = LogLevel.Error,
        Message = "[{serviceTypeName}] Failed to bind configuration from section '{sectionName}': {error}")]
    public static partial IGenericMessage ConfigurationFailed(
        ILogger<T> logger,
        string serviceTypeName,
        string sectionName,
        string error);

    /// <summary>
    /// Logs when configuration binding throws an exception.
    /// </summary>
    [MessageLogging(
        EventId = 61003,
        Level = LogLevel.Error,
        Message = "[{serviceTypeName}] Exception during configuration binding from section '{sectionName}'")]
    public static partial IGenericMessage ConfigurationException(
        ILogger<T> logger,
        Exception exception,
        string serviceTypeName,
        string sectionName);

    /// <summary>
    /// Logs when factory registration fails.
    /// </summary>
    [MessageLogging(
        EventId = 61004,
        Level = LogLevel.Error,
        Message = "[{serviceTypeName}] Failed to register factory: {error}")]
    public static partial IGenericMessage FactoryRegistrationFailed(
        ILogger<T> logger,
        string serviceTypeName,
        string error);

    /// <summary>
    /// Logs when factory registration throws an exception.
    /// </summary>
    [MessageLogging(
        EventId = 61005,
        Level = LogLevel.Error,
        Message = "[{serviceTypeName}] Exception during factory registration")]
    public static partial IGenericMessage FactoryRegistrationException(
        ILogger<T> logger,
        Exception exception,
        string serviceTypeName);

    /// <summary>
    /// Logs when factory resolution from DI fails.
    /// </summary>
    [MessageLogging(
        EventId = 61006,
        Level = LogLevel.Error,
        Message = "[{serviceTypeName}] Failed to resolve factory '{factoryTypeName}' from DI container")]
    public static partial IGenericMessage FactoryResolutionFailed(
        ILogger<T> logger,
        string serviceTypeName,
        string factoryTypeName);

    /// <summary>
    /// Logs when a ServiceType has no configuration section.
    /// </summary>
    [MessageLogging(
        EventId = 61007,
        Level = LogLevel.Warning,
        Message = "[{serviceTypeName}] No configuration section found at '{sectionName}'")]
    public static partial IGenericMessage ConfigurationSectionNotFound(
        ILogger<T> logger,
        string serviceTypeName,
        string sectionName);

    // ═══════════════════════════════════════════════════════════════════════════
    // Diagnostic Events (8061-8080)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs detailed ServiceType information for debugging.
    /// </summary>
    [MessageLogging(
        EventId = 11027,
        Level = LogLevel.Debug,
        Message = "[{serviceTypeName}] Type details - Section: {sectionName}, Factory: {factoryTypeName}, Category: {category}")]
    public static partial IGenericMessage ServiceTypeDetails(
        ILogger<T> logger,
        string serviceTypeName,
        string sectionName,
        string factoryTypeName,
        string category);

    /// <summary>
    /// Logs when collection state is queried.
    /// </summary>
    [MessageLogging(
        EventId = 11028,
        Level = LogLevel.Debug,
        Message = "[{collectionName}] Collection state - Frozen: {isFrozen}, Count: {count}")]
    public static partial IGenericMessage CollectionState(
        ILogger<T> logger,
        string collectionName,
        bool isFrozen,
        int count);

    /// <summary>
    /// Logs the registration order for debugging.
    /// </summary>
    [MessageLogging(
        EventId = 11029,
        Level = LogLevel.Debug,
        Message = "[{collectionName}] Registration order: {order}")]
    public static partial IGenericMessage RegistrationOrder(
        ILogger<T> logger,
        string collectionName,
        string order);

    // ═══════════════════════════════════════════════════════════════════════════
    // Trace-Level Diagnostic Events (8064-8080)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Traces, in a phase loop, that a single service type option is being invoked by name.
    /// Used by the generated Configure phase to name each option as it is configured (the section
    /// name is not available on the option interface, so this is the name-only per-member line).
    /// </summary>
    [MessageLogging(
        EventId = 11030,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] Configuring type option '{serviceTypeName}'")]
    public static partial IGenericMessage TypeOptionConfiguring(
        ILogger<T> logger,
        string collectionName,
        string serviceTypeName);

    /// <summary>
    /// Traces when starting to configure a single service type option.
    /// </summary>
    [MessageLogging(
        EventId = 11031,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] Configure starting for type option '{serviceTypeName}' (section: {sectionName})")]
    public static partial IGenericMessage TypeOptionConfigureStarting(
        ILogger<T> logger,
        string collectionName,
        string serviceTypeName,
        string sectionName);

    /// <summary>
    /// Traces when configure completes for a single service type option.
    /// </summary>
    [MessageLogging(
        EventId = 11032,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] Configure completed for type option '{serviceTypeName}'")]
    public static partial IGenericMessage TypeOptionConfigureCompleted(
        ILogger<T> logger,
        string collectionName,
        string serviceTypeName);

    /// <summary>
    /// Traces when starting to register services for a single service type option.
    /// </summary>
    [MessageLogging(
        EventId = 11033,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] Register starting for type option '{serviceTypeName}'")]
    public static partial IGenericMessage TypeOptionRegisterStarting(
        ILogger<T> logger,
        string collectionName,
        string serviceTypeName);

    /// <summary>
    /// Traces when register completes for a single service type option.
    /// </summary>
    [MessageLogging(
        EventId = 11034,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] Register completed for type option '{serviceTypeName}'")]
    public static partial IGenericMessage TypeOptionRegisterCompleted(
        ILogger<T> logger,
        string collectionName,
        string serviceTypeName);

    /// <summary>
    /// Traces when starting to register factory for a single service type option.
    /// </summary>
    [MessageLogging(
        EventId = 11035,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] RegisterFactory starting for type option '{serviceTypeName}'")]
    public static partial IGenericMessage TypeOptionRegisterFactoryStarting(
        ILogger<T> logger,
        string collectionName,
        string serviceTypeName);

    /// <summary>
    /// Traces when register factory completes for a single service type option.
    /// </summary>
    [MessageLogging(
        EventId = 11036,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] RegisterFactory completed for type option '{serviceTypeName}'")]
    public static partial IGenericMessage TypeOptionRegisterFactoryCompleted(
        ILogger<T> logger,
        string collectionName,
        string serviceTypeName);

    /// <summary>
    /// Traces detailed configuration binding for a type option.
    /// </summary>
    [MessageLogging(
        EventId = 11039,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] Type option '{serviceTypeName}' binding configuration - Section: '{sectionName}', ConfigType: {configurationType}")]
    public static partial IGenericMessage TypeOptionBindingConfiguration(
        ILogger<T> logger,
        string collectionName,
        string serviceTypeName,
        string sectionName,
        string configurationType);

    /// <summary>
    /// Traces when a type option discovers configuration instances.
    /// </summary>
    [MessageLogging(
        EventId = 11040,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] Type option '{serviceTypeName}' found {count} configuration instance(s)")]
    public static partial IGenericMessage TypeOptionConfigurationInstancesFound(
        ILogger<T> logger,
        string collectionName,
        string serviceTypeName,
        int count);

    /// <summary>
    /// Traces individual configuration instance details.
    /// </summary>
    [MessageLogging(
        EventId = 11041,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] Configuration instance: Name='{configName}', Type='{serviceTypeName}'")]
    public static partial IGenericMessage ConfigurationInstanceDetails(
        ILogger<T> logger,
        string collectionName,
        string configName,
        string serviceTypeName);

    /// <summary>
    /// Traces provider instantiation details.
    /// </summary>
    [MessageLogging(
        EventId = 11042,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] Creating provider '{providerType}'")]
    public static partial IGenericMessage CreatingProvider(
        ILogger<T> logger,
        string collectionName,
        string providerType);

    /// <summary>
    /// Traces provider instantiation completion.
    /// </summary>
    [MessageLogging(
        EventId = 11043,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] Provider '{providerType}' created successfully")]
    public static partial IGenericMessage ProviderCreated(
        ILogger<T> logger,
        string collectionName,
        string providerType);

    /// <summary>
    /// Traces when Initialize resolves provider from DI.
    /// </summary>
    [MessageLogging(
        EventId = 11044,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] Resolving provider '{providerInterface}' from DI")]
    public static partial IGenericMessage ResolvingProviderFromDI(
        ILogger<T> logger,
        string collectionName,
        string providerInterface);

    /// <summary>
    /// Traces collection lookup by name.
    /// </summary>
    [MessageLogging(
        EventId = 11045,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] Looking up type by name: '{typeName}'")]
    public static partial IGenericMessage LookingUpByName(
        ILogger<T> logger,
        string collectionName,
        string typeName);

    /// <summary>
    /// Traces collection lookup by ID.
    /// </summary>
    [MessageLogging(
        EventId = 11046,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] Looking up type by ID: '{typeId}'")]
    public static partial IGenericMessage LookingUpById(
        ILogger<T> logger,
        string collectionName,
        string typeId);

    // ═══════════════════════════════════════════════════════════════════════════
    // Provider Events (8081-8099)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs when a factory is registered with a provider.
    /// </summary>
    [MessageLogging(
        EventId = 11047,
        Level = LogLevel.Debug,
        Message = "[{domainName}] Factory registered for type '{typeName}'")]
    public static partial IGenericMessage ProviderFactoryRegistered(
        ILogger<T> logger,
        string domainName,
        string typeName);

    /// <summary>
    /// Logs when getting a service by type.
    /// </summary>
    [MessageLogging(
        EventId = 11048,
        Level = LogLevel.Debug,
        Message = "[{domainName}] Getting service for type '{serviceType}'")]
    public static partial IGenericMessage GettingServiceByType(
        ILogger<T> logger,
        string domainName,
        string serviceType);

    /// <summary>
    /// Logs when creating a service with a factory.
    /// </summary>
    [MessageLogging(
        EventId = 11049,
        Level = LogLevel.Debug,
        Message = "[{domainName}] Creating service with factory '{factoryType}'")]
    public static partial IGenericMessage CreatingServiceWithFactory(
        ILogger<T> logger,
        string domainName,
        string factoryType);

    /// <summary>
    /// Logs when getting a service by configuration name.
    /// </summary>
    [MessageLogging(
        EventId = 11050,
        Level = LogLevel.Debug,
        Message = "[{domainName}] Getting service by name: '{configurationName}'")]
    public static partial IGenericMessage GettingServiceByName(
        ILogger<T> logger,
        string domainName,
        string configurationName);

    /// <summary>
    /// Logs when configuration is loaded for a service.
    /// </summary>
    [MessageLogging(
        EventId = 11051,
        Level = LogLevel.Debug,
        Message = "[{domainName}] Configuration loaded for '{configurationName}', type: '{serviceType}'")]
    public static partial IGenericMessage ConfigurationLoaded(
        ILogger<T> logger,
        string domainName,
        string configurationName,
        string serviceType);

    /// <summary>
    /// Logs when user configuration cache is cleared.
    /// </summary>
    [MessageLogging(
        EventId = 11052,
        Level = LogLevel.Debug,
        Message = "[{domainName}] Cleared {count} cached configuration(s)")]
    public static partial IGenericMessage UserCacheCleared(
        ILogger<T> logger,
        string domainName,
        int count);

    /// <summary>
    /// Logs when service cast succeeds.
    /// </summary>
    [MessageLogging(
        EventId = 11053,
        Level = LogLevel.Debug,
        Message = "[{domainName}] Cast succeeded to '{targetType}'")]
    public static partial IGenericMessage CastSucceeded(
        ILogger<T> logger,
        string domainName,
        string targetType);

    /// <summary>
    /// Logs when service cast fails.
    /// </summary>
    [MessageLogging(
        EventId = 21001,
        Level = LogLevel.Warning,
        Message = "[{domainName}] Cast failed - expected: '{expectedType}', actual: '{actualType}'")]
    public static partial IGenericMessage CastFailed(
        ILogger<T> logger,
        string domainName,
        string expectedType,
        string actualType);

    /// <summary>
    /// Logs when factory registration fails due to null/empty type name.
    /// </summary>
    [MessageLogging(
        EventId = 21002,
        Level = LogLevel.Error,
        Message = "[{domainName}] Factory registration failed: type name is null or empty")]
    public static partial IGenericMessage FactoryRegistrationFailedNullTypeName(
        ILogger<T> logger,
        string domainName);

    /// <summary>
    /// Logs when factory registration fails due to null factory.
    /// </summary>
    [MessageLogging(
        EventId = 21003,
        Level = LogLevel.Error,
        Message = "[{domainName}] Factory registration failed for '{typeName}': factory is null")]
    public static partial IGenericMessage FactoryRegistrationFailedNullFactory(
        ILogger<T> logger,
        string domainName,
        string typeName);

    /// <summary>
    /// Logs when service type is not found in configuration.
    /// </summary>
    [MessageLogging(
        EventId = 61008,
        Level = LogLevel.Error,
        Message = "[{domainName}] Service type is required but was not specified in configuration")]
    public static partial IGenericMessage ServiceTypeRequired(
        ILogger<T> logger,
        string domainName);

    /// <summary>
    /// Logs when no factory is registered for a service type.
    /// </summary>
    [MessageLogging(
        EventId = 61009,
        Level = LogLevel.Error,
        Message = "[{domainName}] No factory registered for type: '{typeName}'")]
    public static partial IGenericMessage NoFactoryRegistered(
        ILogger<T> logger,
        string domainName,
        string typeName);

    /// <summary>
    /// Logs when configuration is not found.
    /// </summary>
    [MessageLogging(
        EventId = 31001,
        Level = LogLevel.Error,
        Message = "[{domainName}] Configuration not found: '{configurationName}'. It does not exist, or it is a Restricted or system-tenant row, which only the system tenant can read.")]
    public static partial IGenericMessage ConfigurationNotFound(
        ILogger<T> logger,
        string domainName,
        string configurationName);

    /// <summary>
    /// Logs when configuration load fails.
    /// </summary>
    [MessageLogging(
        EventId = 61010,
        Level = LogLevel.Error,
        Message = "[{domainName}] Configuration load failed for '{configurationName}' (type: '{typeName}')")]
    public static partial IGenericMessage ConfigurationLoadFailed(
        ILogger<T> logger,
        string domainName,
        string configurationName,
        string typeName);

    /// <summary>
    /// Logs when getting service by name throws an exception.
    /// </summary>
    [MessageLogging(
        EventId = 91000,
        Level = LogLevel.Error,
        Message = "[{domainName}] Error getting service by name: '{configurationName}'")]
    public static partial IGenericMessage GetServiceByNameFailed(
        ILogger<T> logger,
        Exception exception,
        string domainName,
        string configurationName);

    /// <summary>
    /// Logs when getting service by ID is not implemented.
    /// </summary>
    [MessageLogging(
        EventId = 91001,
        Level = LogLevel.Warning,
        Message = "[{domainName}] Get by ID not implemented: {configurationId}")]
    public static partial IGenericMessage GetByIdNotImplemented(
        ILogger<T> logger,
        string domainName,
        int configurationId);

    // ═══════════════════════════════════════════════════════════════════════════
    // Phase Invocation Events (11054-11061, 61011-61012)
    //
    // Emitted by the phase invokers on ServiceTypeCollectionBase and ServiceTypeBase.
    // Each phase reports, at Info, whether it is about to run the body the framework
    // supplied or one an application replaced via the gerund setter, and reports the
    // outcome once the body returns. The sequence numbers answer "in what order did
    // this actually run" — the question that is otherwise unanswerable from a log.
    // ═══════════════════════════════════════════════════════════════════════════

#pragma warning disable MA0026 // TODO is intentional and tracked — see FDW-638.
    // TODO: FDW-638 — repoint at the published documentation URL when the framework reaches GA.
    // Until then this names the in-repo wiki page, which is the only durable target that exists.
#pragma warning restore MA0026
    /// <summary>
    /// The documentation the phase-invocation messages point at, so a reader who sees
    /// "custom implementation" in a log has somewhere to go to find out what that means.
    /// </summary>
    public const string PhaseDocumentation = "wiki/10-TypeCollection-Patterns.md";

    /// <summary>
    /// Logs that a collection phase is about to run the framework-supplied body.
    /// </summary>
    [MessageLogging(
        EventId = 11054,
        Level = LogLevel.Information,
        Message = "[{collectionName}] {phase} (collection #{sequence}) running the DEFAULT implementation — see {documentation}")]
    public static partial IGenericMessage CollectionPhaseDefault(
        ILogger<T> logger,
        string collectionName,
        string phase,
        int sequence,
        string documentation);

    /// <summary>
    /// Logs that a collection phase is about to run a body an application supplied.
    /// </summary>
    [MessageLogging(
        EventId = 11055,
        Level = LogLevel.Information,
        Message = "[{collectionName}] {phase} (collection #{sequence}) running a CUSTOM implementation — see {documentation}")]
    public static partial IGenericMessage CollectionPhaseCustom(
        ILogger<T> logger,
        string collectionName,
        string phase,
        int sequence,
        string documentation);

    /// <summary>
    /// Logs that a collection phase completed.
    /// </summary>
    [MessageLogging(
        EventId = 11056,
        Level = LogLevel.Information,
        Message = "[{collectionName}] {phase} (collection #{sequence}) completed successfully over {optionCount} option(s)")]
    public static partial IGenericMessage CollectionPhaseSucceeded(
        ILogger<T> logger,
        string collectionName,
        string phase,
        int sequence,
        int optionCount);

    /// <summary>
    /// Logs that a collection phase ran with nothing in the collection.
    /// </summary>
    /// <remarks>
    /// Why this is separate from <see cref="CollectionPhaseSucceeded"/> and why it is a Warning: an
    /// empty collection completes without error, so the success line reads
    /// "completed successfully over 0 option(s)" and nothing distinguishes a working host from one
    /// whose options never arrived. That line is the single hardest failure to spot in this system —
    /// a missing package reference produces it, and the first symptom is a route that 404s or a token
    /// nothing claims, far from the cause.
    ///
    /// An empty collection is not always wrong: a host that genuinely uses no external identity
    /// provider registers none. So this is a Warning rather than a failure — it must be visible and
    /// must not stop a boot that is deliberate.
    /// </remarks>
    [MessageLogging(
        EventId = 62010,
        Level = LogLevel.Warning,
        Message = "[{collectionName}] {phase} (collection #{sequence}) ran with NO options registered. "
            + "Nothing joined this collection, so every lookup against it will miss. If that is not "
            + "intended, the entry point is missing a reference to the package holding the "
            + "[Implementation] or [TypeOption] classes — a library never self-registers a plain "
            + "[TypeOption]; the entry point's module initializer scans its referenced assemblies. "
            + "Reference the implementation (or its .Registration package) from the entry point and "
            + "the count here will be non-zero.")]
    public static partial IGenericMessage CollectionPhaseNoOptions(
        ILogger<T> logger,
        string collectionName,
        string phase,
        int sequence);

    /// <summary>
    /// Logs that a collection phase ran with nothing in its own native membership, for a collection
    /// that declared it never uses that surface in the first place.
    /// </summary>
    /// <remarks>
    /// A collection whose members join a sibling TypeCollection instead (see
    /// <c>ServiceTypeCollectionBase{TBase, TInterface}.NativeMembersUnused</c>) has an empty
    /// native membership by design, forever -- not because a package reference is missing. Logging
    /// <see cref="CollectionPhaseNoOptions"/> for it would be a false alarm on every single run, so
    /// this Information-level line takes its place: still visible, but not shaped like the failure
    /// this exists to distinguish from.
    /// </remarks>
    [MessageLogging(
        EventId = 11066,
        Level = LogLevel.Information,
        Message = "[{collectionName}] {phase} (collection #{sequence}) has no native members by design -- "
            + "this collection's real membership is tracked by a sibling collection its phases read "
            + "from instead.")]
    public static partial IGenericMessage CollectionPhaseMembersElsewhere(
        ILogger<T> logger,
        string collectionName,
        string phase,
        int sequence);

    /// <summary>
    /// Logs that an option phase is about to run a body the option or host supplied.
    /// </summary>
    [MessageLogging(
        EventId = 11058,
        Level = LogLevel.Information,
        Message = "[{optionName}] {phase} (option #{ordinal} in {collectionName}) running a CUSTOM implementation — see {documentation}")]
    public static partial IGenericMessage OptionPhaseCustom(
        ILogger<T> logger,
        string optionName,
        string phase,
        int ordinal,
        string collectionName,
        string documentation);

    /// <summary>
    /// Logs that one segment of a phase body is about to run, naming its position in the order and the
    /// call site that installed it.
    /// </summary>
    /// <remarks>
    /// Why it shares 11058's number: this is that message at segment granularity — a supplied body is
    /// about to run — and a result code's number carries the meaning, not the identity of one call site.
    /// Why the origin travels with it: a composed phase is assembled from several places, so "the Register
    /// phase failed" names a body without naming which contributor supplied it. The file and line are
    /// captured where the Append or Prepend was written, which is the only point that still knows.
    /// </remarks>
    [MessageLogging(
        EventId = 11070,
        Level = LogLevel.Information,
        Message = "[{optionName}] {phase} segment #{position} of {segmentCount} running — installed by {origin}")]
    public static partial IGenericMessage PhaseSegmentRunning(
        ILogger<T> logger,
        string optionName,
        string phase,
        int position,
        int segmentCount,
        string origin);

    /// <summary>
    /// Logs that one segment of a phase body completed, so a phase assembled from several contributors
    /// shows which of them actually ran.
    /// </summary>
    [MessageLogging(
        EventId = 11059,
        Level = LogLevel.Information,
        Message = "[{optionName}] {phase} segment #{position} of {segmentCount} completed — installed by {origin}")]
    public static partial IGenericMessage PhaseSegmentSucceeded(
        ILogger<T> logger,
        string optionName,
        string phase,
        int position,
        int segmentCount,
        string origin);

    /// <summary>
    /// Logs that an option phase completed.
    /// </summary>
    [MessageLogging(
        EventId = 11071,
        Level = LogLevel.Information,
        Message = "[{optionName}] {phase} (option #{ordinal} in {collectionName}) completed successfully")]
    public static partial IGenericMessage OptionPhaseSucceeded(
        ILogger<T> logger,
        string optionName,
        string phase,
        int ordinal,
        string collectionName);

    /// <summary>
    /// Logs that a collection phase threw. The exception is converted to a failure result after this
    /// is logged — the caller decides whether a half-registered domain may reach a running application.
    /// </summary>
    [MessageLogging(
        EventId = 61011,
        Level = LogLevel.Error,
        Message = "[{collectionName}] {phase} (collection #{sequence}) FAILED while running the {implementation} implementation")]
    public static partial IGenericMessage CollectionPhaseFailed(
        ILogger<T> logger,
        Exception exception,
        string collectionName,
        string phase,
        int sequence,
        string implementation);

    /// <summary>
    /// Logs the domain whose phase refused, at the point the platform stops running phases.
    /// </summary>
    /// <remarks>
    /// Why this exists separately from the per-collection failure above: PlatformServices returns the
    /// first failing entry's result and stops. The host then exits, and the only thing written was
    /// whatever the failing domain logged for itself — nothing said which domain the platform was
    /// running, how far through the order it had reached, or that the remaining domains never ran.
    ///
    /// The symptom this produced is a process that exits during startup with a message about one
    /// service and no indication that a phase was in progress, which reads as a crash rather than a
    /// deliberate fail-loud. A configuration row is deployable code here: a bad row stops the host,
    /// and the operator needs to know which row.
    /// </remarks>
    [MessageLogging(
        EventId = 61012,
        Level = LogLevel.Critical,
        Message = "Platform {phase} STOPPED at domain '{categoryName}' (entry {position} of {total}); it returned a failure "
            + "and no further domain ran. The host cannot start with a partially registered platform. "
            + "The reason is in that domain's own failure result: {reason}")]
    public static partial IGenericMessage PlatformPhaseStopped(
        ILogger<T> logger,
        string phase,
        string categoryName,
        int position,
        int total,
        string reason);

    /// <summary>
    /// Logs that one domain's phase failed, while the run continues to the next.
    /// </summary>
    /// <remarks>
    /// Fail loud is about being heard, not about stopping. A run that returned at the first failure
    /// reported one broken domain per boot and hid the rest, so a host with four independent faults
    /// took four deploys to reveal them -- each one knowable at the first boot and withheld. Every
    /// domain now runs and every failure is named here; the phase still returns a failure overall, so
    /// nothing is being tolerated, only reported completely.
    /// </remarks>
    [MessageLogging(
        EventId = 61020,
        Level = LogLevel.Critical,
        Message = "Platform {phase} FAILED at domain '{categoryName}' (entry {position} of {total}): {reason}. "
            + "The run continues so every failing domain is reported, and {phase} will "
            + "return a failure once it completes.")]
    public static partial IGenericMessage PlatformPhaseDomainFailed(
        ILogger<T> logger,
        string phase,
        string categoryName,
        int position,
        int total,
        string reason);

    /// <summary>
    /// Logs that one domain's phase was cancelled, while the run continues to the next.
    /// </summary>
    /// <remarks>
    /// A cancel is not a failure (FDW-6067): it is not named among the failing domains, and the phase returns the cancel whole.
    /// </remarks>
    [MessageLogging(
        EventId = 11067,
        Level = LogLevel.Warning,
        Message = "Platform {phase} was cancelled at domain '{categoryName}' (entry {position} of {total}): {reason}. "
            + "The run continues, and {phase} will return the cancel once it completes.")]
    public static partial IGenericMessage PlatformPhaseDomainCancelled(
        ILogger<T> logger,
        string phase,
        string categoryName,
        int position,
        int total,
        string reason);

    /// <summary>
    /// Logs the tally at the end of a phase in which at least one domain failed.
    /// </summary>
    [MessageLogging(
        EventId = 61021,
        Level = LogLevel.Critical,
        Message = "Platform {phase} completed with {failed} of {total} domain(s) failing: {categoryNames}. "
            + "Each failure is logged above with its own reason.")]
    public static partial IGenericMessage PlatformPhaseCompletedWithFailures(
        ILogger<T> logger,
        string phase,
        int failed,
        int total,
        string categoryNames);

    /// <summary>
    /// Logs that an option phase threw. The exception is converted to a failure result after this is
    /// logged, so one throwing option cannot unwind a collect that is handling failures as values.
    /// </summary>
    [MessageLogging(
        EventId = 62012,
        Level = LogLevel.Error,
        Message = "[{optionName}] {phase} (option #{ordinal} in {collectionName}) FAILED while running the {implementation} implementation")]
    public static partial IGenericMessage OptionPhaseFailed(
        ILogger<T> logger,
        Exception exception,
        string optionName,
        string phase,
        int ordinal,
        string collectionName,
        string implementation);


    /// <summary>
    /// Logs that an option's phase body returned a failure result rather than throwing.
    /// </summary>
    [MessageLogging(
        EventId = 61013,
        Level = LogLevel.Error,
        Message = "[{optionName}] {phase} (option #{ordinal} in {collectionName}) returned a failure: {reason}")]
    public static partial IGenericMessage OptionPhaseReportedFailure(
        ILogger<T> logger,
        string optionName,
        string phase,
        int ordinal,
        string collectionName,
        string reason);

    /// <summary>
    /// Logs that a collection's collect stopped because one of its options returned a failure.
    /// </summary>
    [MessageLogging(
        EventId = 61014,
        Level = LogLevel.Error,
        Message = "[{collectionName}] {phase} stopped at option '{optionName}', which returned a failure: {reason}")]
    public static partial IGenericMessage CollectionPhaseStopped(
        ILogger<T> logger,
        string collectionName,
        string phase,
        string optionName,
        string reason);

    /// <summary>
    /// Logged when a command reaches a service type that declares no service to run it.
    /// </summary>
    /// <remarks>
    /// Warning rather than Error: nothing is broken at this point, and the caller still gets a
    /// failure result to act on. What it records is that something resolved a service type whose
    /// whole job is to register during the three phases, expecting a service that was never meant
    /// to exist — a wiring mistake, and one that would otherwise surface far from its cause.
    /// </remarks>
    [MessageLogging(
        EventId = 61015,
        Level = LogLevel.Warning,
        Message = "A {commandType} command was dispatched to {serviceTypeName}, which declares no service to run it")]
    public static partial IGenericMessage NoServiceToExecute(
        ILogger<T> logger,
        string commandType,
        string serviceTypeName);

    /// <summary>
    /// Logs that a phase setter was handed nothing.
    /// </summary>
    /// <remarks>
    /// Reported rather than thrown. These setters run in constructors, which run during module
    /// initialization before Main() — a throw there surfaces as a TypeInitializationException naming
    /// the type but not the call, and it takes the process down before any host has said what it was
    /// doing. Reporting leaves the existing body in place, which is the honest outcome: the caller
    /// contributed nothing, and everything already chained still runs.
    /// </remarks>
    [MessageLogging(
        EventId = 62013,
        Level = LogLevel.Error,
        Message = "[{optionName}] {phase} was handed a null body by {setter}; the existing body is unchanged")]
    public static partial IGenericMessage PhaseBodyNull(
        ILogger<T> logger,
        string optionName,
        string phase,
        string setter);

    // ── The domain-registration pyramid ─────────────────────────────────────────────────────────
    // DefaultServiceProvider already narrates the FACTORY registry: which factories it resolved, how
    // many it drained, and — Critical — when it drained none. It cannot narrate anything above that,
    // because it is one generic type shared by ~12 domains and it is constructed long after the
    // decisions that determine what it will find. Three facts live only up here, in the collection:
    //
    //   * how many options the domain collected, and which — the provider sees only what survived
    //   * which concrete provider was bound to which DI service type — the key a consumer injects
    //   * whether the domain's configuration source was ever registered — the provider's own
    //     constructor never learns that one was SUPPOSED to be, so a provider with no parent looks
    //     to it exactly like a provider that does not need one
    //
    // These live in ONE place, not per domain, for the reason the catalog gives: the same logical
    // meaning must be the same number everywhere. Every collection passes its own name, and calls
    // them through an ILogger<TCollection>, so SourceContext names the collection while the EventId
    // stays constant across all of them.
    //
    // Volume thins as severity rises: Trace per declaration and per provider construction, Debug for
    // the per-domain summaries, Information for the one milestone a default-verbosity reader needs,
    // and the category-6 tier for the setup faults — a registration that did not happen is a
    // boot-time configuration fault, not an unexpected internal one.

    /// <summary>
    /// Logs that a collection has declared its domain provider with the container. Trace: one line
    /// per domain per host, at the moment the declaration is made rather than when it is honoured.
    /// </summary>
    /// <remarks>
    /// The pair to <c>DomainProviderConstructing</c>. Seeing this line without ever seeing that one
    /// means nothing in the host ever asked the domain for a service — which is a different problem
    /// from the domain being unable to serve, and the two are otherwise indistinguishable.
    /// </remarks>
    /// <remarks>
    /// Why this names the DI service type and not the concrete provider, while the construction line
    /// below does the opposite: at declaration time the contract is the only thing that exists, and it
    /// is the thing a consumer has to inject. The concrete type is reported where there is an instance
    /// to report it from. Each line names what it actually has rather than restating a compile-time
    /// generic that no one at that point has yet built.
    /// </remarks>
    [MessageLogging(
        EventId = 11060,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] declared its domain provider for DI service type '{providerServiceType}'; construction deferred to first scope")]
    public static partial IGenericMessage DomainProviderDeclared(
        ILogger<T> logger,
        string collectionName,
        string providerServiceType);

    /// <summary>
    /// Logs each construction of the domain provider. Trace: one line per scope per domain — the
    /// highest-volume line in this set, and the only one that says a scope actually wanted the domain.
    /// </summary>
    [MessageLogging(
        EventId = 11061,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] constructing domain provider '{providerType}' for this scope")]
    public static partial IGenericMessage DomainProviderConstructing(
        ILogger<T> logger,
        string collectionName,
        string providerType);

    /// <summary>
    /// Logs the outcome of the option collect. Debug: one line per domain per host, summarising what
    /// the per-option Trace lines listed individually.
    /// </summary>
    [MessageLogging(
        EventId = 11062,
        Level = LogLevel.Debug,
        Message = "[{collectionName}] options collected: {count} option(s) — [{optionNames}]")]
    public static partial IGenericMessage DomainOptionsCollected(
        ILogger<T> logger,
        string collectionName,
        int count,
        string optionNames);

    /// <summary>
    /// Logs that the domain provider took its configuration source. Debug: one line per scope per
    /// domain, and the positive counterpart of <c>DomainHasNoConfigurationSource</c>.
    /// </summary>
    [MessageLogging(
        EventId = 11063,
        Level = LogLevel.Debug,
        Message = "[{collectionName}] domain provider '{providerType}' took '{configurationProviderType}' as its configuration source")]
    public static partial IGenericMessage DomainConfigurationSourceAttached(
        ILogger<T> logger,
        string collectionName,
        string providerType,
        string configurationProviderType);

    /// <summary>
    /// Logs that a domain finished phase 2. Information: the one milestone per domain a reader at
    /// default verbosity needs — what came up, with which options, and behind which DI service type.
    /// </summary>
    /// <remarks>
    /// The DI service type is carried because "the domain registered" is not actionable without it:
    /// the failure this whole set exists to make visible reads as a service option being unknown, and
    /// the first thing that answers it is knowing which provider a consumer is actually injecting.
    /// </remarks>
    [MessageLogging(
        EventId = 11064,
        Level = LogLevel.Information,
        Message = "[{collectionName}] registered: {count} service option(s) — [{optionNames}]; consumers reach them through '{providerServiceType}'")]
    public static partial IGenericMessage DomainRegistered(
        ILogger<T> logger,
        string collectionName,
        int count,
        string optionNames,
        string providerServiceType);

    /// <summary>
    /// Logs an option registering its factory with an already-live domain provider. Trace: one line
    /// per option that wires itself during Initialize rather than Register.
    /// </summary>
    /// <remarks>
    /// <paramref name="declaringType"/> is the type that performed the registration, so a base
    /// registering on a derived option's behalf is distinguishable from the option's own wiring.
    /// </remarks>
    [MessageLogging(
        EventId = 11065,
        Level = LogLevel.Trace,
        Message = "{declaringType} registered factory '{factoryType}' for service option '{optionName}' with the live domain provider")]
    public static partial IGenericMessage OptionFactoryRegistered(
        ILogger<T> logger,
        string declaringType,
        string optionName,
        string factoryType);

    /// <summary>
    /// Logs a domain whose provider is registered but which collected no options at all.
    /// </summary>
    /// <remarks>
    /// Warning, and the textbook case for that tier: the domain LOADED — its provider is resolvable
    /// and every consumer injecting it will get one — but it is unusable, because a provider with no
    /// options can create nothing. It is not Critical here because nothing has asked yet; a host may
    /// legitimately reference a domain's package without referencing any of its option packages.
    /// The moment something does ask, <c>DefaultServiceProvider</c> reports the empty registry at
    /// Critical, and this line is what says whether the options were never declared (this fired) or
    /// declared and then lost (this did not).
    /// </remarks>
    [MessageLogging(
        EventId = 61016,
        Level = LogLevel.Warning,
        Message = "[{collectionName}] registered '{providerServiceType}' but collected ZERO options — the provider is resolvable and can create nothing. Reference the package(s) declaring this domain's [Implementation] types.")]
    public static partial IGenericMessage DomainRegisteredWithNoOptions(
        ILogger<T> logger,
        string collectionName,
        string providerServiceType);

    /// <summary>
    /// Logs a domain provider refusing the configuration source it was offered.
    /// </summary>
    /// <remarks>
    /// Error: one operation failed. Both participating types are named because the two causes look
    /// identical from the message alone — the provider rejecting a source it cannot use, and the
    /// wrong source having been resolved for it — and they have opposite fixes.
    /// </remarks>
    /// <remarks>
    /// <paramref name="reason"/> is nullable because <c>CurrentMessage</c> is: a refusal that carried
    /// no message is a different fact from one that carried an empty one, and substituting a stand-in
    /// string here would erase the difference at the only place it is visible.
    /// </remarks>
    [MessageLogging(
        EventId = 61017,
        Level = LogLevel.Error,
        Message = "[{collectionName}] domain provider '{providerType}' refused '{configurationProviderType}' as its configuration source: {reason}")]
    public static partial IGenericMessage DomainConfigurationSourceRejected(
        ILogger<T> logger,
        string collectionName,
        string providerType,
        string configurationProviderType,
        string? reason);

    /// <summary>
    /// Logs a domain provider constructed with no configuration source at all.
    /// </summary>
    /// <remarks>
    /// Critical, for the same reason an empty factory registry is: this instance cannot resolve a
    /// single configuration row for the rest of its scope, so every <c>Get(name)</c> on it fails and
    /// every one of those failures is a symptom of this line. It is reported HERE and not by the
    /// provider because the provider cannot know the difference — a null parent is simply what it
    /// was constructed with, whereas the collection is the thing that knows one was meant to arrive.
    /// </remarks>
    /// <remarks>
    /// Category 6, not 9: the configuration provider is missing because nothing registered it, which
    /// is a setup fault in how the host was composed — not an unexpected internal condition.
    /// </remarks>
    [MessageLogging(
        EventId = 61018,
        Level = LogLevel.Critical,
        Message = "[{collectionName}] no '{configurationProviderType}' is registered, so domain provider '{providerType}' has NO configuration source — every lookup by name on this domain fails for the life of this scope.")]
    public static partial IGenericMessage DomainHasNoConfigurationSource(
        ILogger<T> logger,
        string collectionName,
        string providerType,
        string configurationProviderType);

    /// <summary>
    /// Logs an option failing to register its factory with an already-live domain provider.
    /// </summary>
    /// <remarks>
    /// Error, and it carries the option and factory names because the failure is otherwise invisible:
    /// these registrations happen during Initialize, where several call sites still return success to
    /// the host afterwards. Without this line the domain simply comes up one option short.
    /// </remarks>
    [MessageLogging(
        EventId = 61019,
        Level = LogLevel.Error,
        Message = "{declaringType} could not register factory '{factoryType}' for service option '{optionName}': {reason}. '{optionName}' will not be creatable.")]
    public static partial IGenericMessage OptionFactoryRegistrationFailed(
        ILogger<T> logger,
        string declaringType,
        string optionName,
        string factoryType,
        string? reason);

    // ═══════════════════════════════════════════════════════════════════════════
    // Service lifetimes (FDW-4640)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs that a singleton takes a scoped service in its constructor.
    /// </summary>
    /// <remarks>
    /// A singleton lives as long as the process; the scoped service it takes was meant to live for one scope, so the singleton keeps the first scope's instance for every later
    /// caller, whatever tenant or request that caller belongs to. WaitHoldGate shipped in 1.5.0 this way.
    /// </remarks>
    [MessageLogging(
        EventId = 61022,
        Level = LogLevel.Critical,
        Message = "Singleton service '{singletonService}' (implemented by '{implementation}') takes the scoped service '{dependencyService}' as its constructor parameter '{parameter}'. "
            + "A singleton lives for the whole process, so it would keep the first scope's instance for every later caller. Make the singleton scoped, or give it a provider that "
            + "creates the service fresh on every call.")]
    public static partial IGenericMessage SingletonTakesScopedService(
        ILogger<T> logger,
        string singletonService,
        string implementation,
        string dependencyService,
        string parameter);

    /// <summary>
    /// Logs that a singleton takes a transient service in its constructor.
    /// </summary>
    [MessageLogging(
        EventId = 61023,
        Level = LogLevel.Critical,
        Message = "Singleton service '{singletonService}' (implemented by '{implementation}') takes the transient service '{dependencyService}' as its constructor parameter '{parameter}'. "
            + "A singleton lives for the whole process, so it would keep the one instance it was given and the transient lifetime would never apply. Register the service as a singleton "
            + "if it holds no state, make the singleton transient or scoped, or give it a provider that builds the service fresh on every call.")]
    public static partial IGenericMessage SingletonTakesTransientService(
        ILogger<T> logger,
        string singletonService,
        string implementation,
        string dependencyService,
        string parameter);

    /// <summary>
    /// Logs that a host reached Initialize without Configure having set its service provider to validate lifetimes.
    /// </summary>
    [MessageLogging(
        EventId = 61024,
        Level = LogLevel.Critical,
        Message = "The host's service provider was not built to validate service lifetimes: PlatformServices.Configure did not run on its builder. "
            + "Call PlatformServices.Configure before Register so ValidateScopes and ValidateOnBuild are on in every environment.")]
    public static partial IGenericMessage ContainerValidationNotConfigured(ILogger<T> logger);

    /// <summary>
    /// Logs that a singleton registration could not be resolved from the built provider.
    /// </summary>
    [MessageLogging(
        EventId = 61025,
        Level = LogLevel.Critical,
        Message = "Singleton service '{service}' could not be resolved from the built provider: {reason}")]
    public static partial IGenericMessage SingletonCannotBeResolved(
        ILogger<T> logger,
        string service,
        string reason);

    /// <summary>
    /// Logs the total of the lifetime findings in a host's registrations.
    /// </summary>
    [MessageLogging(
        EventId = 61026,
        Level = LogLevel.Critical,
        Message = "The registrations hold {count} singleton(s) that depend on a scoped or transient service; each is named above. The host does not start until they are cleared.")]
    public static partial IGenericMessage ServiceLifetimeFindings(
        ILogger<T> logger,
        int count);

    /// <summary>
    /// Logs the total of the lifetime findings when the host has chosen to start with them.
    /// </summary>
    [MessageLogging(
        EventId = 61027,
        Level = LogLevel.Warning,
        Message = "The registrations hold {count} singleton(s) that depend on a scoped or transient service; each is named above. The host starts anyway because "
            + "PlatformServices.LifetimeFindingsFailStartup was set to false before Register.")]
    public static partial IGenericMessage ServiceLifetimeFindingsTolerated(
        ILogger<T> logger,
        int count);

    /// <summary>
    /// Logs a type that declares no whole-seconds default for a field its configuration may leave out (FDW-4904): a connect, command or
    /// request timeout. The host does not start.
    /// </summary>
    [MessageLogging(
        EventId = 61028,
        Level = LogLevel.Critical,
        Message = "The {typeName} type declares no default in whole seconds for {field}; declare one in the type's DeclaredDefaults or state it with ServiceTypeDefaults.Override before Register")]
    public static partial IGenericMessage DeclaredSecondsNotDeclared(
        ILogger<T> logger,
        string typeName,
        string field);

    /// <summary>
    /// Logs a whole-seconds default that is below one second (FDW-4904). Zero reaches a database driver as "no timeout", so it is refused.
    /// </summary>
    [MessageLogging(
        EventId = 61029,
        Level = LogLevel.Critical,
        Message = "The {typeName} type's default for {field} is {seconds} seconds; it must be at least one second")]
    public static partial IGenericMessage DeclaredSecondsNotPositive(
        ILogger<T> logger,
        string typeName,
        string field,
        int seconds);

    /// <summary>
    /// Logs a configuration that states a timeout below one second (FDW-4904). Zero reaches a database driver as "no timeout", so the service is
    /// not built.
    /// </summary>
    [MessageLogging(
        EventId = 61031,
        Level = LogLevel.Error,
        Message = "The {typeName} configuration states {field} as {seconds} seconds; it must be at least one second, or left out to take the type's default")]
    public static partial IGenericMessage StatedSecondsNotPositive(
        ILogger<T> logger,
        string typeName,
        string field,
        int seconds);

    /// <summary>Logs a type that declares no whole-number default for a configuration field (FDW-4959).</summary>
    [MessageLogging(
        EventId = 61033,
        Level = LogLevel.Critical,
        Message = "The {typeName} type declares no whole-number default for {field}; declare one in the type's DeclaredDefaults or state it with ServiceTypeDefaults.Override before Register")]
    public static partial IGenericMessage DeclaredCountNotDeclared(
        ILogger<T> logger,
        string typeName,
        string field);

    /// <summary>Logs a whole-number default below one (FDW-4959).</summary>
    [MessageLogging(
        EventId = 61034,
        Level = LogLevel.Critical,
        Message = "The {typeName} type's default for {field} is {value}; it must be at least one")]
    public static partial IGenericMessage DeclaredCountNotPositive(
        ILogger<T> logger,
        string typeName,
        string field,
        int value);

    /// <summary>Logs a type that declares no true-or-false default for a configuration field (FDW-4959).</summary>
    [MessageLogging(
        EventId = 61035,
        Level = LogLevel.Critical,
        Message = "The {typeName} type declares no true-or-false default for {field}; declare one in the type's DeclaredDefaults or state it with ServiceTypeDefaults.Override before Register")]
    public static partial IGenericMessage DeclaredFlagNotDeclared(
        ILogger<T> logger,
        string typeName,
        string field);

    /// <summary>Logs a configuration that states a whole number below one for a field that needs at least one (FDW-4959).</summary>
    [MessageLogging(
        EventId = 61036,
        Level = LogLevel.Error,
        Message = "The {typeName} configuration states {field} as {value}; it must be at least one, or left out to take the type's default")]
    public static partial IGenericMessage StatedCountNotPositive(
        ILogger<T> logger,
        string typeName,
        string field,
        int value);

    /// <summary>Logs a host configuration that states a limit as text that is not a whole number (FDW-7103).</summary>
    [MessageLogging(
        EventId = 61037,
        Level = LogLevel.Error,
        Message = "The host's configuration states {key} as '{text}' for the {typeName} type; it must be a whole number of at least one, or left out to take the type's default")]
    public static partial IGenericMessage StatedCountNotANumber(
        ILogger<T> logger,
        string typeName,
        string key,
        string text);

    /// <summary>Logs a type whose declared limit is below zero (FDW-8981); zero is a limit that means none.</summary>
    [MessageLogging(
        EventId = 61049,
        Level = LogLevel.Critical,
        Message = "The {typeName} type's default for the limit {field} is {value}; it must be zero (no limit) or more")]
    public static partial IGenericMessage DeclaredLimitNegative(
        ILogger<T> logger,
        string typeName,
        string field,
        long value);

    /// <summary>Logs a host configuration that states a limit below zero (FDW-8981); zero is a limit that means none.</summary>
    [MessageLogging(
        EventId = 61050,
        Level = LogLevel.Error,
        Message = "The host's configuration states {key} as {value} for the {typeName} type; it must be zero (no limit) or more, or left out to take the type's default")]
    public static partial IGenericMessage StatedLimitNegative(
        ILogger<T> logger,
        string typeName,
        string key,
        long value);

    /// <summary>Logs a host configuration that states a limit as text that is not a whole number (FDW-8981).</summary>
    [MessageLogging(
        EventId = 61051,
        Level = LogLevel.Error,
        Message = "The host's configuration states {key} as '{text}' for the {typeName} type; it must be a whole number, zero meaning no limit, or left out to take the type's default")]
    public static partial IGenericMessage StatedLimitNotANumber(
        ILogger<T> logger,
        string typeName,
        string key,
        string text);

    /// <summary>Logs a host configuration that states a true-or-false setting as text that is neither (FDW-6901).</summary>
    [MessageLogging(
        EventId = 61047,
        Level = LogLevel.Error,
        Message = "The host's configuration states {key} as '{text}' for the {typeName} type; it must be true or false, or left out to take the type's default")]
    public static partial IGenericMessage StatedFlagNotTrueOrFalse(
        ILogger<T> logger,
        string typeName,
        string key,
        string text);

    /// <summary>Logs a type that declares no name default for a configuration field (FDW-6901).</summary>
    [MessageLogging(
        EventId = 61048,
        Level = LogLevel.Critical,
        Message = "The {typeName} type declares no name default for {field}; declare one in the type's DeclaredDefaults or state it with ServiceTypeDefaults.Override before Register")]
    public static partial IGenericMessage DeclaredNameNotDeclared(
        ILogger<T> logger,
        string typeName,
        string field);

    /// <summary>
    /// Logs a domain configuration provider a collection declared to attach at start (FDW-8314) that the built host has no registration for.
    /// </summary>
    [MessageLogging(
        EventId = 62015,
        Level = LogLevel.Critical,
        Message = "[{collectionName}] declares that it builds the domain provider '{service}', which the host has no registration for, so the host does not start",
        ClientMessage = "A domain the host declares is not registered, so the host does not start")]
    public static partial IGenericMessage DomainProviderNotRegistered(
        ILogger<T> logger,
        string collectionName,
        string service);

    /// <summary>
    /// Logs a declared domain configuration provider whose registration could not build it at start (FDW-8314): the factory threw, usually
    /// because a service it needs is not registered.
    /// </summary>
    [MessageLogging(
        EventId = 62016,
        Level = LogLevel.Critical,
        Message = "[{collectionName}] could not build the domain provider '{service}' at start: {reason}. The host does not start",
        ClientMessage = "A domain the host declares could not be built, so the host does not start")]
    public static partial IGenericMessage DomainProviderCannotBeBuilt(
        ILogger<T> logger,
        string collectionName,
        string service,
        string reason);

    /// <summary>
    /// Logs a service declared to attach at start (FDW-8314) whose registration does not build a domain configuration provider.
    /// </summary>
    [MessageLogging(
        EventId = 62014,
        Level = LogLevel.Critical,
        Message = "[{collectionName}] declares '{service}' to attach at start, but its registration builds '{builtType}', which is not a domain configuration provider. The host does not start",
        ClientMessage = "A service the host declares as a domain is not one, so the host does not start")]
    public static partial IGenericMessage DeclaredServiceNotADomainProvider(
        ILogger<T> logger,
        string collectionName,
        string service,
        string builtType);

    /// <summary>
    /// Logs a declared domain configuration provider that was built at start and whose every attach was accepted (FDW-8314).
    /// </summary>
    [MessageLogging(
        EventId = 11069,
        Level = LogLevel.Trace,
        Message = "[{collectionName}] built the domain provider '{service}' at start; every implementation it attached was accepted")]
    public static partial IGenericMessage DomainProviderAttachedAtStart(
        ILogger<T> logger,
        string collectionName,
        string service);
}

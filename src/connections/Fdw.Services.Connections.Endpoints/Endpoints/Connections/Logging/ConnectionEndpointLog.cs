using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Endpoints.Logging;

/// <summary>
/// Message logging for connection endpoint operations.
/// EventId range: 21000–21007, 31000–31004, 41000, 61000, 71000, 71002–71004, 71006–71009, 91000; log lines 11000–11006 (band 1)
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ENDPOINTS6")]
public static partial class ConnectionEndpointLog<T>
{
    /// <summary>Logs when the optional connection setup step fails during connection creation.</summary>
    [MessageLogging(EventId = 71000, Level = LogLevel.Warning, Message = "Connection setup failed for '{connectionName}': {error}")]
    public static partial IGenericMessage ConnectionSetupFailed(ILogger<T> logger, string connectionName, string error);

    /// <summary>Logs when a capabilities request is made for an unknown connection type.</summary>
    [MessageLogging(EventId = 31000, Level = LogLevel.Warning, Message = "Connection type '{connectionTypeName}' not found when resolving capabilities.")]
    public static partial IGenericMessage ConnectionTypeNotFound(ILogger<T> logger, string connectionTypeName);

    /// <summary>Logs when capabilities are successfully resolved for a connection type.</summary>
    [MessageLogging(EventId = 11000, Level = LogLevel.Trace, Message = "Resolved capabilities for connection type '{connectionTypeName}'.")]
    public static partial IGenericMessage CapabilitiesResolved(ILogger<T> logger, string connectionTypeName);

    /// <summary>Logs when an in-memory connection configuration test is starting.</summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Trace, Message = "Testing in-memory connection config for '{connectionName}'")]
    public static partial IGenericMessage TestingConnectionConfig(ILogger<T> logger, string connectionName);

    /// <summary>Logs when an in-memory connection configuration test succeeded.</summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Information, Message = "Connection config test succeeded for '{connectionName}'")]
    public static partial IGenericMessage ConnectionConfigTestSucceeded(ILogger<T> logger, string connectionName);

    /// <summary>Logs when an in-memory connection configuration test failed.</summary>
    [MessageLogging(EventId = 71002, Level = LogLevel.Warning, Message = "Connection config test failed for '{connectionName}': {message}")]
    public static partial IGenericMessage ConnectionConfigTestFailed(ILogger<T> logger, string connectionName, string message);

    /// <summary>Logs when building a connection from configuration failed.</summary>
    [MessageLogging(EventId = 91000, Level = LogLevel.Error, Message = "Failed to build connection from config for '{connectionName}': {message}")]
    public static partial IGenericMessage ConnectionConfigBuildFailed(ILogger<T> logger, string connectionName, string message);

    /// <summary>Logs when a modification is rejected because the connection is a system configuration.</summary>
    [MessageLogging(EventId = 41000, Level = LogLevel.Warning, Message = "Rejected modification of system connection '{connectionName}' — system configurations are read-only")]
    public static partial IGenericMessage SystemConnectionReadOnly(ILogger<T> logger, string connectionName);

    /// <summary>Logs when a connection test's health record is queued to be written after the test answers (FDW-9639).</summary>
    [MessageLogging(EventId = 19650, Level = LogLevel.Trace, Message = "Queued the health check record of connection '{connectionName}': healthy={isHealthy}")]
    public static partial IGenericMessage HealthCheckQueued(ILogger<T> logger, string connectionName, bool isHealthy);

    /// <summary>Logs when a connection is not found while retrieving health history.</summary>
    [MessageLogging(EventId = 31001, Level = LogLevel.Warning, Message = "Connection '{connectionName}' not found when retrieving health history")]
    public static partial IGenericMessage HealthHistoryConnectionNotFound(ILogger<T> logger, string connectionName);

    /// <summary>Logs when loading health history fails.</summary>
    [MessageLogging(EventId = 71004, Level = LogLevel.Warning, Message = "Failed to load health history for connection '{connectionName}': {error}")]
    public static partial IGenericMessage HealthHistoryLoadFailed(ILogger<T> logger, string connectionName, string error);

    /// <summary>Logs when a connection configuration is not found during an endpoint operation.</summary>
    [MessageLogging(EventId = 31002, Level = LogLevel.Warning, Message = "Connection '{connectionName}' not found")]
    public static partial IGenericMessage ConnectionNotFound(ILogger<T> logger, string connectionName);

    /// <summary>Logs when typed-body lookup is skipped during a delete (FDW013 failure-path coverage).</summary>
    [MessageLogging(EventId = 11004, Level = LogLevel.Debug, Message = "Typed body lookup skipped during delete of connection '{connectionName}' (connectionId={connectionId}); proceeding with parent delete only")]
    public static partial IGenericMessage TypedBodyLookupSkipped(ILogger<T> logger, string connectionName, System.Guid connectionId);

    /// <summary>Logs when a create/update request enables health checks without any trigger that would ever run them.</summary>
    [MessageLogging(EventId = 21007, Level = LogLevel.Warning, Message = "Connection '{connectionName}' has HealthCheckEnabled=true but no trigger is configured (HealthCheckOnStartup=false and HealthCheckIntervalSeconds is null) — this would never be checked; refusing to save")]
    public static partial IGenericMessage HealthCheckEnabledWithoutTrigger(ILogger<T> logger, string connectionName);

    /// <summary>A request tried to choose where a connection's credentials are stored (FDW-1086).</summary>
    // Why Warning: the request is refused; a caller naming a secret is either a stale client or a probe.
    [MessageLogging(EventId = 21000, Level = LogLevel.Warning, Message = "Connection '{connectionName}' refused: the request set '{property}', which only the server sets")]
    public static partial IGenericMessage CredentialReferenceRefused(ILogger<T> logger, string connectionName, string property);

    /// <summary>An update stated a member a connection does not store, so there was nothing for it to change (FDW-1177).</summary>
    // Why Warning: the request is refused; a caller stating it is a stale client that believes the member does something.
    [MessageLogging(EventId = 21001, Level = LogLevel.Warning, Message = "Connection '{connectionName}' update refused: it states '{property}', which a connection does not store")]
    public static partial IGenericMessage ConnectionMemberNotSettable(ILogger<T> logger, string connectionName, string property);

    /// <summary>A connection's credentials were stored; the count only, never a value or a secret name.</summary>
    // Why Information: a credential change is an operator-visible event worth an audit line.
    [MessageLogging(EventId = 11005, Level = LogLevel.Information, Message = "Stored {count} credential(s) for connection '{connectionName}'")]
    public static partial IGenericMessage CredentialsStored(ILogger<T> logger, string connectionName, int count);

    /// <summary>A secret a connection no longer names could not be deleted; it is never read again.</summary>
    // Why Warning: nothing is broken for the caller, but an orphaned secret is left for an operator to remove.
    [MessageLogging(EventId = 71006, Level = LogLevel.Warning, Message = "Secret '{secretKey}' that connection '{connectionName}' no longer names could not be deleted: {reason}")]
    public static partial IGenericMessage CredentialRetireFailed(ILogger<T> logger, string connectionName, string secretKey, string reason);

    /// <summary>A secret a connection names was not deleted because the credential store did not mint it; it belongs to whoever keeps it.</summary>
    // Why Information: this is the designed outcome for a secret an operator keeps, not a fault; the line records what was left.
    [MessageLogging(EventId = 11006, Level = LogLevel.Information, Message = "Secret '{secretKey}' in secret manager '{secretManagerName}' was left in place: the credential store did not create it for connection '{connectionName}'")]
    public static partial IGenericMessage CredentialLeftAlone(ILogger<T> logger, string connectionName, string secretManagerName, string secretKey);

    /// <summary>The secret manager holding a connection's replaced credentials could not be opened to delete them.</summary>
    // Why Warning: the save succeeded; the old secrets are orphaned until an operator removes them.
    [MessageLogging(EventId = 71007, Level = LogLevel.Warning, Message = "Secret manager '{secretManagerName}' could not be opened to delete the secrets connection '{connectionName}' replaced: {reason}")]
    public static partial IGenericMessage CredentialSecretManagerUnavailable(ILogger<T> logger, string connectionName, string secretManagerName, string reason);

    /// <summary>The health check of a tested connection was not recorded because the connection's configuration could not be read (FDW-10708).</summary>
    // Why Warning: the test was answered; its entry is missing from the connection's health history.
    [MessageLogging(EventId = 71009, Level = LogLevel.Warning, Message = "The health check of connection '{connectionName}' was not recorded: its configuration could not be read: {reason}")]
    public static partial IGenericMessage HealthCheckNotRecorded(ILogger<T> logger, string connectionName, string reason);

    /// <summary>The credential secret manager refused or failed to store one credential of a connection (FDW-1176); the field and the store's result code, never a value.</summary>
    // Why Error: the connection is not saved and nothing the caller can change fixes it; an operator must read the store's own log.
    [MessageLogging(EventId = 71008, Level = LogLevel.Error, Message = "Connection '{connectionName}' was not saved: the credential store failed to store '{field}' (store result {reason})")]
    public static partial IGenericMessage CredentialWriteFailed(ILogger<T> logger, string connectionName, string field, string reason);

    /// <summary>The server setting naming the credential secret manager is empty (FDW-1086).</summary>
    // Why Error: no connection's credentials can be stored until an operator sets it.
    [MessageLogging(EventId = 61000, Level = LogLevel.Error, Message = "Connection credentials cannot be stored: the server setting '{setting}' names no secret manager")]
    public static partial IGenericMessage CredentialStoreNotConfigured(ILogger<T> logger, string setting);

    /// <summary>A caller who is not a platform administrator tried to change credentials a connection keeps in an external secret manager (FDW-1327).</summary>
    // Why Warning: the request is refused; someone is trying to change what an administrator pinned.
    [MessageLogging(EventId = 21002, Level = LogLevel.Warning, Message = "Connection '{connectionName}' refused: its credentials are kept in a secret manager a platform administrator named, and only a platform administrator may change them")]
    public static partial IGenericMessage CredentialsManagedExternally(ILogger<T> logger, string connectionName);

    /// <summary>A request named where a connection's credentials are kept and also sent their values (FDW-1327).</summary>
    // Why Warning: the request is refused; the caller must choose one of the two.
    [MessageLogging(EventId = 21003, Level = LogLevel.Warning, Message = "Connection '{connectionName}' refused: the request names where its credentials are kept and also sends their values")]
    public static partial IGenericMessage CredentialReferenceAndValue(ILogger<T> logger, string connectionName);

    /// <summary>An administrator named a secret in the form the credential store mints for its own credentials (FDW-1327).</summary>
    // Why Warning: the request is refused; such a name could be another connection's secret, which the store would delete.
    [MessageLogging(EventId = 21004, Level = LogLevel.Warning, Message = "Connection '{connectionName}' refused: it names a secret in the form the credential store mints")]
    public static partial IGenericMessage ExternalSecretNameReserved(ILogger<T> logger, string connectionName);

    /// <summary>The secret manager or a secret an administrator named for a connection cannot be used (FDW-1327); the field and the reason, never a value.</summary>
    // Why Warning: the request is refused; the administrator must fix the name or the secret manager, nothing is stored.
    [MessageLogging(EventId = 21005, Level = LogLevel.Warning, Message = "Connection '{connectionName}' refused: the '{field}' credential in secret manager '{secretManagerName}' cannot be used ({reason})")]
    public static partial IGenericMessage ExternalCredentialUnavailable(ILogger<T> logger, string connectionName, string field, string secretManagerName, string reason);

    /// <summary>Logs that Connection health was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 31003, Level = LogLevel.Warning, Message = "Connection health was not found, or is not visible to the caller", ClientMessage = "Connection health was not found")]
    public static partial IGenericMessage GetConnectionHealthConnectionhealthNotFound(ILogger<T> logger);

    /// <summary>Logs that Enable connection was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 31004, Level = LogLevel.Warning, Message = "Enable connection was not found, or is not visible to the caller", ClientMessage = "Enable connection was not found")]
    public static partial IGenericMessage EnableConnectionEnableconnectionNotFound(ILogger<T> logger);

    /// <summary>Logs that the request failed: A reason is required to enable a connection.</summary>
    [MessageLogging(EventId = 21006, Level = LogLevel.Warning, Message = "A reason is required to enable a connection", ClientMessage = "A reason is required to enable a connection")]
    public static partial IGenericMessage EnableConnectionAReasonIsRequiredTo(ILogger<T> logger);

    /// <summary>Logs a request to give a connection to an organization that does not state where it goes, or states two places (FDW-10001).</summary>
    [MessageLogging(EventId = 21008, Level = LogLevel.Warning,
        Message = "Connection '{connectionName}' was not moved: the request must state either 'organizationId', or 'wholeTenant' as true, and not both",
        ClientMessage = "State either 'organizationId', or 'wholeTenant' as true, and not both")]
    public static partial IGenericMessage ConnectionOrganizationNotStated(ILogger<T> logger, string connectionName);

    /// <summary>Logs a connection made for an organization by a caller who acts in no tenant (FDW-10001).</summary>
    [MessageLogging(EventId = 21009, Level = LogLevel.Warning,
        Message = "Connection '{connectionName}' was not made in organization {organizationId}: the caller acts in no tenant",
        ClientMessage = "A connection can only be made in an organization of the tenant you act in")]
    public static partial IGenericMessage ConnectionOrganizationWithoutTenant(ILogger<T> logger, string connectionName, Guid organizationId);
}

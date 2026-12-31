using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Logging;

/// <summary>
/// MessageLogging for the connections granted to tenants and assigned to organizations (FDW-1581).
/// EventId ranges: 12810-12814 (done), 22810-22813 (invalid input, 400), 32810-32814 (not found, 404), 42810-42813 (conflict, 409),
/// 72810-72811 (store failures, 500), 102810 (a grant of another tenant, 403).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("CONNECTIONS")]
public static partial class ConnectionGrantsLog<T>
{
    /// <summary>Logs that a connection was granted.</summary>
    [MessageLogging(EventId = 12810, Level = LogLevel.Information, Message = "Connection '{connectionName}' was granted to tenant '{tenantId}' for '{purpose}' (folder '{folder}')")]
    public static partial IGenericMessage Granted(ILogger<T> logger, string connectionName, Guid tenantId, string purpose, string folder);

    /// <summary>Logs that a grant was taken back.</summary>
    [MessageLogging(EventId = 12811, Level = LogLevel.Information, Message = "Connection '{connectionName}' was taken back from tenant '{tenantId}' for '{purpose}'")]
    public static partial IGenericMessage Revoked(ILogger<T> logger, string connectionName, Guid tenantId, string purpose);

    /// <summary>Logs that a connection was assigned to an organization.</summary>
    [MessageLogging(EventId = 12812, Level = LogLevel.Information, Message = "Grant '{grantId}' was assigned to organization '{organizationId}' for '{purpose}' (base folder '{baseFolder}')")]
    public static partial IGenericMessage Assigned(ILogger<T> logger, Guid grantId, Guid organizationId, string purpose, string baseFolder);

    /// <summary>Logs that an assignment was superseded with nothing in its place (FDW-3396).</summary>
    [MessageLogging(EventId = 12813, Level = LogLevel.Information, Message = "The assignment of '{purpose}' to organization '{organizationId}' was superseded: it takes no new files and still reads the files stored under it")]
    public static partial IGenericMessage Unassigned(ILogger<T> logger, string purpose, Guid organizationId);

    /// <summary>Logs that an assignment of the grant and base folder already in force was kept as it is (FDW-3396).</summary>
    [MessageLogging(EventId = 12814, Level = LogLevel.Information, Message = "Grant '{grantId}' is already assigned to organization '{organizationId}' for '{purpose}' with the same base folder; the assignment in force was kept")]
    public static partial IGenericMessage AssignmentKept(ILogger<T> logger, Guid grantId, Guid organizationId, string purpose);

    /// <summary>Logs that a required text was not given.</summary>
    [MessageLogging(EventId = 22810, Level = LogLevel.Warning, Message = "A connection grant or assignment was refused: it has no {field}")]
    public static partial IGenericMessage FieldRequired(ILogger<T> logger, string field);

    /// <summary>Logs that a folder is not a valid folder.</summary>
    [MessageLogging(EventId = 22811, Level = LogLevel.Warning, Message = "The {what} folder '{folder}' was refused: {reason}")]
    public static partial IGenericMessage FolderInvalid(ILogger<T> logger, string what, string? folder, string? reason);

    /// <summary>Logs that the tenant does not exist.</summary>
    [MessageLogging(EventId = 32810, Level = LogLevel.Warning, Message = "Tenant '{tenantId}' does not exist")]
    public static partial IGenericMessage TenantNotFound(ILogger<T> logger, Guid tenantId);

    /// <summary>Logs that the connection being granted is not one the platform has, or could not be opened.</summary>
    [MessageLogging(EventId = 32811, Level = LogLevel.Warning, Message = "Connection '{connectionName}' was not found or could not be opened: {reason}", ClientMessage = "Connection '{connectionName}' was not found or could not be opened.")]
    public static partial IGenericMessage ConnectionNotOpened(ILogger<T> logger, string connectionName, string? reason);

    /// <summary>Logs a purpose that is not one connections are granted for (FDW-3673).</summary>
    [MessageLogging(EventId = 22812, Level = LogLevel.Warning, Message = "'{purpose}' is not a purpose connections are granted for; the purposes are {purposes}")]
    public static partial IGenericMessage PurposeUnknown(ILogger<T> logger, string purpose, string purposes);

    /// <summary>Logs a folder given for a purpose that takes none (FDW-3673).</summary>
    [MessageLogging(EventId = 22813, Level = LogLevel.Warning, Message = "The {what} for '{purpose}' names the folder '{folder}', and that purpose takes no folder")]
    public static partial IGenericMessage FolderNotTaken(ILogger<T> logger, string what, string purpose, string folder);

    /// <summary>Logs a connection that does not fit the purpose it is granted for (FDW-3673).</summary>
    [MessageLogging(EventId = 42813, Level = LogLevel.Warning, Message = "Connection '{connectionName}' does not fit '{purpose}': {reason}")]
    public static partial IGenericMessage UnfitForPurpose(ILogger<T> logger, string connectionName, string purpose, string reason);

    /// <summary>Logs that the grant does not exist.</summary>
    [MessageLogging(EventId = 32812, Level = LogLevel.Warning, Message = "There is no grant of connection '{connectionName}' to tenant '{tenantId}' for '{purpose}'")]
    public static partial IGenericMessage GrantNotFound(ILogger<T> logger, string connectionName, Guid tenantId, string purpose);

    /// <summary>Logs that a grant named by its id does not exist.</summary>
    [MessageLogging(EventId = 32813, Level = LogLevel.Warning, Message = "There is no grant '{grantId}'")]
    public static partial IGenericMessage GrantIdNotFound(ILogger<T> logger, Guid grantId);

    /// <summary>Logs that the organization has no assignment for the purpose.</summary>
    [MessageLogging(EventId = 32814, Level = LogLevel.Warning, Message = "Organization '{organizationId}' has no connection assigned for '{purpose}'")]
    public static partial IGenericMessage AssignmentNotFound(ILogger<T> logger, Guid organizationId, string purpose);

    /// <summary>Logs that the tenant already holds the grant.</summary>
    [MessageLogging(EventId = 42810, Level = LogLevel.Warning, Message = "Tenant '{tenantId}' already holds connection '{connectionName}' for '{purpose}'")]
    public static partial IGenericMessage GrantExists(ILogger<T> logger, Guid tenantId, string connectionName, string purpose);

    /// <summary>Logs that a grant was kept because organizations are assigned to it.</summary>
    [MessageLogging(EventId = 42811, Level = LogLevel.Warning, Message = "The grant of '{connectionName}' to tenant '{tenantId}' was kept: {assignments} assignments use it, in force or superseded, and the files stored under a superseded one still read through it")]
    public static partial IGenericMessage GrantAssigned(ILogger<T> logger, string connectionName, Guid tenantId, int assignments);

    /// <summary>Logs that the grant is for another purpose than the assignment.</summary>
    [MessageLogging(EventId = 42812, Level = LogLevel.Warning, Message = "Grant '{grantId}' is for '{grantPurpose}', not '{purpose}'")]
    public static partial IGenericMessage PurposeDiffers(ILogger<T> logger, Guid grantId, string grantPurpose, string purpose);

    /// <summary>Logs that a read from the store failed.</summary>
    [MessageLogging(EventId = 72810, Level = LogLevel.Error, Message = "{what} could not be read: {reason}")]
    public static partial IGenericMessage ReadFailed(ILogger<T> logger, string what, string? reason);

    /// <summary>Logs that a write to the store failed.</summary>
    [MessageLogging(EventId = 72811, Level = LogLevel.Error, Message = "{what} could not be written: {reason}")]
    public static partial IGenericMessage WriteFailed(ILogger<T> logger, string what, string? reason);

    /// <summary>Logs that the grant belongs to a tenant the organization is not in.</summary>
    [MessageLogging(EventId = 102810, Level = LogLevel.Warning, Message = "Grant '{grantId}' was refused for organization '{organizationId}': it was granted to another tenant")]
    public static partial IGenericMessage NotTheTenantsGrant(ILogger<T> logger, Guid grantId, Guid organizationId);
}

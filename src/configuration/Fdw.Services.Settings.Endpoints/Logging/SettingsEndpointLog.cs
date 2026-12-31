using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings.Endpoints.Logging;

/// <summary>
/// High-performance MessageLogging for settings endpoint operations.
/// EventId range: 7020-7049
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ENDPOINTS12")]
public static partial class SettingsEndpointLog<T>
{
    /// <summary>Logs when listing server settings.</summary>
    [MessageLogging(EventId = 11000, Level = LogLevel.Trace,
        Message = "Listing server settings")]
    public static partial IGenericMessage ListingServerSettings(ILogger<T> logger);

    /// <summary>Logs when getting a server setting by name.</summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Trace,
        Message = "Getting server setting '{settingName}'")]
    public static partial IGenericMessage GettingServerSetting(ILogger<T> logger, string settingName);

    /// <summary>Logs when a server setting is created.</summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Information,
        Message = "Created server setting '{settingName}'")]
    public static partial IGenericMessage CreatedServerSetting(ILogger<T> logger, string settingName);

    /// <summary>Logs when a server setting is updated.</summary>
    [MessageLogging(EventId = 11003, Level = LogLevel.Information,
        Message = "Updated server setting '{settingName}'")]
    public static partial IGenericMessage UpdatedServerSetting(ILogger<T> logger, string settingName);

    /// <summary>Logs when listing tenant settings.</summary>
    [MessageLogging(EventId = 11004, Level = LogLevel.Trace,
        Message = "Listing tenant settings for tenant '{tenantId}'")]
    public static partial IGenericMessage ListingTenantSettings(ILogger<T> logger, string tenantId);

    /// <summary>Logs that a value was stored on a server setting whose record is switched off, so the value is not in force (FDW-8356).</summary>
    [MessageLogging(EventId = 11010, Level = LogLevel.Warning,
        Message = "A value was stored on server setting '{settingName}', whose record is switched off, so the value is not in force",
        ClientMessage = "The value was stored. The record of setting '{settingName}' is switched off, so the value is not in force; send isActive true to make it active.")]
    public static partial IGenericMessage ValueNotInForce(ILogger<T> logger, string settingName);

    /// <summary>Logs that a server setting was stored and its description could not be read for the answer (FDW-10803).</summary>
    [MessageLogging(EventId = 11011, Level = LogLevel.Warning,
        Message = "Server setting '{settingName}': its description could not be read for the answer: {reason}",
        ClientMessage = "The description could not be read for setting '{settingName}', so this answer has none.")]
    public static partial IGenericMessage DescriptionNotRead(ILogger<T> logger, string settingName, string reason);

    /// <summary>Logs that the server settings were listed and their descriptions could not be read for the answer (FDW-10803).</summary>
    [MessageLogging(EventId = 11012, Level = LogLevel.Warning,
        Message = "The server settings were listed; their descriptions could not be read for the answer: {reason}",
        ClientMessage = "The descriptions could not be read, so this list shows none.")]
    public static partial IGenericMessage DescriptionsNotReadForList(ILogger<T> logger, string reason);

    /// <summary>Logs when a tenant setting is created.</summary>
    [MessageLogging(EventId = 11005, Level = LogLevel.Information,
        Message = "Created tenant setting '{settingName}' for tenant '{tenantId}'")]
    public static partial IGenericMessage CreatedTenantSetting(ILogger<T> logger, string settingName, string tenantId);

    /// <summary>Logs when a tenant setting is updated.</summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Information,
        Message = "Updated tenant setting '{settingName}' for tenant '{tenantId}'")]
    public static partial IGenericMessage UpdatedTenantSetting(ILogger<T> logger, string settingName, string tenantId);

    /// <summary>Logs when listing role settings.</summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Trace,
        Message = "Listing role settings for role '{roleName}' in tenant '{tenantId}'")]
    public static partial IGenericMessage ListingRoleSettings(ILogger<T> logger, string roleName, string tenantId);

    /// <summary>Logs when a role setting is created.</summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Information,
        Message = "Created role setting '{settingName}' for role '{roleName}' in tenant '{tenantId}'")]
    public static partial IGenericMessage CreatedRoleSetting(ILogger<T> logger, string settingName, string roleName, string tenantId);

    /// <summary>Logs when a role setting is updated.</summary>
    [MessageLogging(EventId = 11009, Level = LogLevel.Information,
        Message = "Updated role setting '{settingName}' for role '{roleName}' in tenant '{tenantId}'")]
    public static partial IGenericMessage UpdatedRoleSetting(ILogger<T> logger, string settingName, string roleName, string tenantId);

    /// <summary>Logs when a server setting is not found.</summary>
    [MessageLogging(EventId = 31000, Level = LogLevel.Warning,
        Message = "Server setting '{settingName}' not found")]
    public static partial IGenericMessage ServerSettingNotFound(ILogger<T> logger, string settingName);

    /// <summary>Logs when a tenant setting is not found.</summary>
    [MessageLogging(EventId = 31001, Level = LogLevel.Warning,
        Message = "Tenant setting '{settingName}' not found for tenant '{tenantId}'")]
    public static partial IGenericMessage TenantSettingNotFound(ILogger<T> logger, string settingName, string tenantId);

    /// <summary>Logs when a role setting is not found.</summary>
    [MessageLogging(EventId = 31002, Level = LogLevel.Warning,
        Message = "Role setting '{settingName}' not found for role '{roleName}' in tenant '{tenantId}'")]
    public static partial IGenericMessage RoleSettingNotFound(ILogger<T> logger, string settingName, string roleName, string tenantId);

    /// <summary>Logs when a server setting already exists.</summary>
    [MessageLogging(EventId = 41000, Level = LogLevel.Warning,
        Message = "Server setting '{settingName}' already exists")]
    public static partial IGenericMessage ServerSettingAlreadyExists(ILogger<T> logger, string settingName);
}

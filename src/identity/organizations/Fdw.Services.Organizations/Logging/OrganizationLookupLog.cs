using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Organizations.Logging;

/// <summary>Messages of reading an organization from the configuration store (FDW-4573). Each reason a lookup fails is its own message.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ORGLOOKUP")]
public static partial class OrganizationLookupLog<T>
{
    /// <summary>Logs that no current organization has the Id.</summary>
    [MessageLogging(EventId = 30001, Level = LogLevel.Warning, Message = "Organization {organizationId} does not exist, or is not visible to the caller", ClientMessage = "The organization was not found")]
    public static partial IGenericMessage OrganizationNotFound(ILogger<T> logger, Guid organizationId);

    /// <summary>Logs that a tenant has no default organization.</summary>
    [MessageLogging(EventId = 30002, Level = LogLevel.Warning, Message = "Tenant {tenantId} has no default organization the caller can see", ClientMessage = "The tenant has no default organization")]
    public static partial IGenericMessage NoDefaultOrganization(ILogger<T> logger, Guid tenantId);

    /// <summary>Logs that the setting that states how many organizations one read takes is not set, or is below one (FDW-4828).</summary>
    [MessageLogging(EventId = 60002, Level = LogLevel.Error, Message = "The organizations of a tenant cannot be listed: the setting '{setting}' is not set to a whole number of one or more",
        ClientMessage = "Organizations cannot be listed here: the setting {setting} is not set.")]
    public static partial IGenericMessage ReadSizeNotSet(ILogger<T> logger, string setting);

    /// <summary>Logs that a tenant has more organizations than the read size the setting states, so listing them would hide some (FDW-4828).</summary>
    [MessageLogging(EventId = 60003, Level = LogLevel.Error, Message = "The tenant has more than the {size} organizations the setting '{setting}' lets one list read, so a part of them will not be listed",
        ClientMessage = "There are more organizations than the setting {setting} lets this list show.")]
    public static partial IGenericMessage ReadSizeTooSmall(ILogger<T> logger, string setting, int size);
}

using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Configuration.Logging;

/// <summary>MessageLogging for providers limited to a scope.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SERVICES")]
public static partial class ConfigurationScopeLog<T>
{
    /// <summary>Logs that a provider was limited to a scope.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="typeName">The domain's implementation contract.</param>
    /// <param name="scope">The scope.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11380, Level = LogLevel.Trace, Message = "The provider of {typeName} is limited to the {scope}")]
    public static partial IGenericMessage Limited(ILogger<T> logger, string typeName, string scope);

    /// <summary>Logs that a scope does not apply to a domain.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="typeName">The domain's implementation contract.</param>
    /// <param name="scope">The scope.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 21730, Level = LogLevel.Warning, Message = "{typeName} has no members in the {scope}: the domain does not take part in scopes of that kind",
        ClientMessage = "{typeName} cannot be limited to the {scope}")]
    public static partial IGenericMessage DomainNotScoped(ILogger<T> logger, string typeName, string scope);

    /// <summary>Logs that a member was not made in a scope, because it states another owner or cannot have this one.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="typeName">The domain's implementation contract.</param>
    /// <param name="name">The member's name.</param>
    /// <param name="scope">The scope.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 21731, Level = LogLevel.Warning, Message = "{typeName} '{name}' was not saved in the {scope}: it states another owner, or cannot belong to this one",
        ClientMessage = "'{name}' was not saved: it cannot belong to the {scope}")]
    public static partial IGenericMessage OwnedElsewhere(ILogger<T> logger, string typeName, string name, string scope);

    /// <summary>Logs that a write through a scope found its member outside the scope. The client text does not show that the member is there.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="typeName">The domain's implementation contract.</param>
    /// <param name="memberId">The member.</param>
    /// <param name="scope">The scope.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31070, Level = LogLevel.Warning, Message = "{typeName} {memberId} is not in the {scope}, so nothing was written",
        ClientMessage = "No such {typeName} was found in the {scope}")]
    public static partial IGenericMessage OutsideScope(ILogger<T> logger, string typeName, Guid memberId, string scope);

    /// <summary>Logs that a write through a scope was undone, because it left its member outside the scope.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="typeName">The domain's implementation contract.</param>
    /// <param name="name">The member's name.</param>
    /// <param name="scope">The scope.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 21732, Level = LogLevel.Warning, Message = "{typeName} '{name}' was not saved: the write leaves it outside the {scope}",
        ClientMessage = "'{name}' was not saved: it would not be in the {scope}")]
    public static partial IGenericMessage LeavesScope(ILogger<T> logger, string typeName, string name, string scope);

    /// <summary>Logs that a provider was not limited to a workspace, because the host has no workspaces.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="workspace">The workspace.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91731, Level = LogLevel.Error, Message = "No provider can be limited to workspace '{workspace}': this host has no workspaces",
        ClientMessage = "This server has no workspaces")]
    public static partial IGenericMessage WorkspacesUnavailable(ILogger<T> logger, string workspace);
}

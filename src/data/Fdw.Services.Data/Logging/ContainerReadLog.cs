using Fdw.Messages;
using Fdw.MessageLogging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>
/// MessageLogging for the refusal of a read of a container that states who may read it: one method and code per reason, the code is the number
/// (5xxxx answers 401, 10xxxx answers 403, 9xxxx answers 500). A caller without the container's permission is <see cref="DataGatewayLogger{T}.ContainerAccessDenied"/>.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class ContainerReadLog<T>
{
    /// <summary>ContainerCallerNotIdentified: the container states who may read it and no caller is established.</summary>
    [MessageLogging(EventId = 51031, Level = LogLevel.Warning, Message = "A read of container '{container}', which states who may read it, has no caller established",
        ClientMessage = "Sign in to read this data.")]
    public static partial IGenericMessage ContainerCallerNotIdentified(ILogger<T> logger, string container);

    /// <summary>PathPolicyDenied: a policy of the container's path does not admit the caller.</summary>
    [MessageLogging(EventId = 101031, Level = LogLevel.Warning, Message = "User '{userId}' may not read container '{container}': the policy '{policy}' of path '{path}' denies it ({reason})",
        ClientMessage = "You may not read some of the data this asks for. Ask an administrator for access.",
        TypeCode = new[] { 'C', 'O', 'N', 'T', 'A', 'I', 'N', 'E', 'R', 'R', 'E', 'A', 'D' })]
    public static partial IGenericMessage PathPolicyDenied(ILogger<T> logger, string userId, string container, string path, string policy, string reason);

    /// <summary>PathPolicyUnknown: a path names a policy this host does not have, so nobody is admitted by it.</summary>
    [MessageLogging(EventId = 91051, Level = LogLevel.Error, Message = "Container '{container}' cannot be read: path '{path}' names the policy '{policy}', which this host does not have",
        ClientMessage = "This data cannot be read: its access policy is not known to the server.")]
    public static partial IGenericMessage PathPolicyUnknown(ILogger<T> logger, string container, string path, string policy);

    /// <summary>PathPolicyUndecided: a policy of the container's path gave no decision, so nobody is admitted by it.</summary>
    [MessageLogging(EventId = 91052, Level = LogLevel.Error, Message = "Container '{container}' cannot be read: the policy '{policy}' of path '{path}' gave no decision ({reason})",
        ClientMessage = "This data cannot be read: its access policy could not be decided.")]
    public static partial IGenericMessage PathPolicyUndecided(ILogger<T> logger, string container, string path, string policy, string reason);
}

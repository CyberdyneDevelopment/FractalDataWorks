using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Logging;

/// <summary>
/// MessageLogging for the keys a host adds to a person's session. A host that registers a key wrongly, or opens a connection without preparing the values, is a host that is wrong (6); a value that cannot be read is
/// a dependency that failed (7). No message states a value. EventId range: 61302 to 61304 and 71302 to 71304.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("USERSESSIONKEY")]
public static partial class UserSessionKeysLog<T>
{
    /// <summary>Logs a key whose name cannot be used.</summary>
    [MessageLogging(EventId = 61302, Level = LogLevel.Critical,
        Message = "Session key '{name}' cannot be added: a name is letters and digits, begins with a letter, is none of the names the framework sets itself and is added once")]
    public static partial IGenericMessage NameNotUsable(ILogger<T> logger, string name);

    /// <summary>Logs a session planned for a person whose values were not prepared.</summary>
    [MessageLogging(EventId = 61303, Level = LogLevel.Error,
        Message = "A connection was to be opened for person {userId}, but the values of the host's session keys were not prepared; the code that opens it calls UserSessionKeys.Prepare first")]
    public static partial IGenericMessage NotPrepared(ILogger<T> logger, Guid userId);

    /// <summary>Logs a key that reads its value as the person whose session waits for it.</summary>
    [MessageLogging(EventId = 61304, Level = LogLevel.Error,
        Message = "The value of a session key for person {userId} is being read as that person, whose session waits for the value; read it in the system's context")]
    public static partial IGenericMessage ReadAsThePerson(ILogger<T> logger, Guid userId);

    /// <summary>Logs a value that could not be read, so the command that needed it does not run.</summary>
    [MessageLogging(EventId = 71302, Level = LogLevel.Error,
        Message = "The value of session key '{name}' for person {userId} could not be read, so the command does not run: {reason}",
        ClientMessage = "What you may see could not be read")]
    public static partial IGenericMessage NotRead(ILogger<T> logger, string name, Guid userId, string? reason);

    /// <summary>Logs a value a session cannot hold, so the command that needed it does not run.</summary>
    [MessageLogging(EventId = 71303, Level = LogLevel.Error,
        Message = "The value of session key '{name}' for person {userId} has {length} characters; a session holds plain ASCII of at most {longest}, so the command does not run",
        ClientMessage = "What you may see is more than one session holds")]
    public static partial IGenericMessage ValueNotUsable(ILogger<T> logger, string name, Guid userId, int length, int longest);

    /// <summary>Logs a read of the values that threw.</summary>
    [MessageLogging(EventId = 71304, Level = LogLevel.Error,
        Message = "The values of the host's session keys for person {userId} could not be read, so the command does not run",
        ClientMessage = "What you may see could not be read")]
    public static partial IGenericMessage ReadThrew(ILogger<T> logger, Exception exception, Guid userId);
}

using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Sessions;

/// <summary>Reads what a refused session check says.</summary>
public static class SessionRefusals
{
    // The codes of SessionLog.SessionNotLive and SessionLog.SessionUserRevoked.
    private const string NotLive = "SESSION-51501";
    private const string PersonEnded = "SESSION-51503";

    /// <summary>Tells a session that has ended, or was never one of the service, from a session that could not be read.</summary>
    /// <param name="refused">The answer of a session check.</param>
    /// <returns>True when the session has ended; false when it stands or when nobody could tell.</returns>
    public static bool IsEnded(Result refused) => refused.IsFailure && Named(refused.Messages);

    /// <inheritdoc cref="IsEnded(Result)"/>
    /// <typeparam name="T">The type of the value the check answers.</typeparam>
    public static bool IsEnded<T>(Result<T> refused) => refused.IsFailure && Named(refused.Messages);

    private static bool Named(IReadOnlyList<IGenericMessage> messages)
        => messages.Any(message
            => string.Equals(message.Code, NotLive, StringComparison.Ordinal) || string.Equals(message.Code, PersonEnded, StringComparison.Ordinal));
}

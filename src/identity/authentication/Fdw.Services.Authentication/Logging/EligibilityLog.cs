using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Authentication.Steps;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Logging;

/// <summary>
/// MessageLogging for deciding whether a principal may hold a token.
/// </summary>
/// <remarks>EventId range: 91202; log lines 11259–11260 (band 1)</remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("AUTHENTICATION")]
internal static partial class EligibilityLog<T>
{
    /// <summary>The account is in a state that permits issuance.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="principalId">The principal.</param>
    [MessageLogging(EventId = 11259, Level = LogLevel.Trace,
        Message = "Principal {principalId} may be issued a token")]
    internal static partial IGenericMessage Permitted(
        ILogger<T> logger, Guid principalId);

    /// <summary>Issuance was refused.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="principalId">The principal.</param>
    /// <param name="reason">Why.</param>
    [MessageLogging(EventId = 11260, Level = LogLevel.Information,
        Message = "Principal {principalId} was refused a token: {reason}")]
    internal static partial IGenericMessage Denied(
        ILogger<T> logger, Guid principalId, string reason);

    /// <summary>No principal was supplied to decide about.</summary>
    /// <param name="logger">The logger.</param>
    [MessageLogging(EventId = 91202, Level = LogLevel.Error,
        Message = "A principal must be supplied to decide eligibility")]
    internal static partial IGenericMessage PrincipalMissing(ILogger<T> logger);
}

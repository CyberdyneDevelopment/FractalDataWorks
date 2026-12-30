using System;
using Fdw.Results;

namespace Fdw.Services.Abstractions;

/// <summary>
/// Reads the three outcomes of a find: the read failed, the read found nothing, the read found the value (FDW-8952).
/// </summary>
/// <remarks>
/// Why this lives beside <see cref="IDomainConfigurationProvider"/>: that a success with no value means the row is not there is the provider's contract, not a rule of results.
/// A configuration provider answers a failed read with a failure and an absent row with a <see cref="None"/>
/// (<c>DomainConfigurationProviderBase.Get</c> by name or id). A reader that guarded a failure and a missing value together and
/// answered "not found" for both told a caller that a configuration was missing when the store was down, and replaced the read's own code,
/// category (so the HTTP status and retry advice) and message. This is the one way to say the difference: the failure is kept as it came,
/// and only an absent value is answered with the reader's own not-found failure.
/// </remarks>
public static class AbsentValueExtensions
{
    /// <summary>Answers the caller's own not-found failure for a read that answered a <see cref="None"/>, and nothing else.</summary>
    /// <typeparam name="T">The type of the value the read was declared to carry.</typeparam>
    /// <param name="read">The result of the read.</param>
    /// <param name="absent">Builds the failure for a value that is not there. It runs only when the read answered a None, so the log line its message writes is written only then.</param>
    /// <returns>The read itself when it succeeded, failed or was cancelled; the failure <paramref name="absent"/> builds when it answered a None.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<T> WhenAbsent<T>(this Result<T> read, Func<Result<T>> absent) =>
        read.IsNone ? absent() : read;
}

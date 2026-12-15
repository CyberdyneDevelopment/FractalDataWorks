using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.RateLimiting.Abstractions;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.RateLimiting;

/// <summary>
/// Reads what a rate limit policy holds its callers to from the platform's settings (FDW-1945), for the company the request
/// belongs to (FDW-1946).
/// </summary>
/// <remarks>
/// <para>
/// One reader for every request. A setting that is not set, or holds a value the limiter cannot use, is a refusal that names
/// it and never a made-up number: an absent setting must not read as no limit, nor as some other limit. Which values the
/// settings hold is each host's baseline runtime script; which an operator changed is the settings page.
/// </para>
/// <para>
/// A company's own value for a setting wins over the server's, unless the server's value is locked. That layering is the
/// platform's own (<see cref="IEffectiveSettingsProvider"/>), so a company that set nothing is held to the server's number and
/// nothing here chooses between the two. A request that belongs to no company is held to the server's.
/// </para>
/// </remarks>
public static class RateLimitAllowances
{
    /// <summary>
    /// The 1.8.0 synchronous form of <c>Read</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<RateLimitAllowance> Read(IEffectiveSettingsProvider settings, IRateLimitPolicy policy, Guid? tenantId, ILogger logger)
        => Read(settings, policy, tenantId, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>
    /// Reads a policy's allowance.
    /// </summary>
    /// <param name="settings">The settings the allowance is resolved from.</param>
    /// <param name="policy">The policy whose allowance is read.</param>
    /// <param name="tenantId">The company the request belongs to, or null for a request that belongs to none.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the reads of the settings.</param>
    /// <returns>The allowance, or the refusal naming the first setting that cannot be used.</returns>
    public static async Task<IGenericResult<RateLimitAllowance>> Read(
        IEffectiveSettingsProvider settings, IRateLimitPolicy policy, Guid? tenantId, ILogger logger, CancellationToken cancellationToken = default)
    {
        var reader = new RateLimitAllowanceReader(settings, policy, tenantId, logger, cancellationToken);
        var requestsPerWindow = await reader.Positive(RateLimitAllowanceFields.RequestsPerWindow).ConfigureAwait(false);
        var window = await reader.Seconds(RateLimitAllowanceFields.WindowSeconds).ConfigureAwait(false);
        var allowBurst = await reader.Flag(RateLimitAllowanceFields.AllowBurst).ConfigureAwait(false);
        var burstLimit = await reader.Positive(RateLimitAllowanceFields.BurstLimit).ConfigureAwait(false);
        var algorithm = await reader.Named(RateLimitAllowanceFields.Algorithm, RateLimitAlgorithms.ByName, RateLimitAlgorithms.NotFound).ConfigureAwait(false);
        var segmentsPerWindow = await reader.Positive(RateLimitAllowanceFields.SegmentsPerWindow).ConfigureAwait(false);
        var queueExceededRequests = await reader.Flag(RateLimitAllowanceFields.QueueExceededRequests).ConfigureAwait(false);
        var queueLimit = await reader.NotNegative(RateLimitAllowanceFields.QueueLimit).ConfigureAwait(false);
        var partitioning = await reader.Named(RateLimitAllowanceFields.Partitioning, RateLimitPartitionings.ByName, RateLimitPartitionings.NotFound).ConfigureAwait(false);
        var allowance = new RateLimitAllowance(
            requestsPerWindow, window, allowBurst, burstLimit, algorithm, segmentsPerWindow, queueExceededRequests, queueLimit, partitioning);

        return reader.Refusal is { } refusal
            ? GenericResult<RateLimitAllowance>.Failure(refusal)
            : GenericResult<RateLimitAllowance>.Success(allowance);
    }
}

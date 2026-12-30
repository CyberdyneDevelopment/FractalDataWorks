using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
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
    /// Reads a policy's allowance.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="settings">The settings the allowance is resolved from.</param>
    /// <param name="policy">The policy whose allowance is read.</param>
    /// <param name="tenantId">The company the request belongs to, or null for a request that belongs to none.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the reads of the settings.</param>
    /// <returns>The allowance, or the refusal naming the first setting that cannot be used.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<RateLimitAllowance>> Read<TOwner>(
        IEffectiveSettingsProvider settings, IRateLimitPolicy policy, Guid? tenantId, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var reader = new RateLimitAllowanceReader(settings, policy, tenantId, logger.ForOwner<RateLimitAllowanceReader>());
        var requestsPerWindow = await reader.Positive(RateLimitAllowanceFields.RequestsPerWindow, cancellationToken).ConfigureAwait(false);
        var window = await reader.Seconds(RateLimitAllowanceFields.WindowSeconds, cancellationToken).ConfigureAwait(false);
        var allowBurst = await reader.Flag(RateLimitAllowanceFields.AllowBurst, cancellationToken).ConfigureAwait(false);
        var burstLimit = await reader.Positive(RateLimitAllowanceFields.BurstLimit, cancellationToken).ConfigureAwait(false);
        var algorithm = await reader.Named(RateLimitAllowanceFields.Algorithm, RateLimitAlgorithms.ByName, RateLimitAlgorithms.NotFound, cancellationToken).ConfigureAwait(false);
        var segmentsPerWindow = await reader.Positive(RateLimitAllowanceFields.SegmentsPerWindow, cancellationToken).ConfigureAwait(false);
        var queueExceededRequests = await reader.Flag(RateLimitAllowanceFields.QueueExceededRequests, cancellationToken).ConfigureAwait(false);
        var queueLimit = await reader.NotNegative(RateLimitAllowanceFields.QueueLimit, cancellationToken).ConfigureAwait(false);
        var partitioning = await reader.Named(RateLimitAllowanceFields.Partitioning, RateLimitPartitionings.ByName, RateLimitPartitionings.NotFound, cancellationToken).ConfigureAwait(false);
        var allowance = new RateLimitAllowance(
            requestsPerWindow, window, allowBurst, burstLimit, algorithm, segmentsPerWindow, queueExceededRequests, queueLimit, partitioning);

        return reader.Refusal is { } refusal
            ? refusal.PassUp<RateLimitAllowance>()
            : Result<RateLimitAllowance>.Succeeded(allowance);
    }
}

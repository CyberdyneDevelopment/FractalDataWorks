using System;
using System.Collections.Concurrent;
using System.Threading;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Data.Limits;

/// <summary>
/// The rate buckets and the concurrency gates a gateway enforces connection limits with, kept per limit of one connection row.
/// </summary>
/// <remarks>
/// <para>
/// A connection's name is unique only within a tenant, so two tenants may each hold a connection of one name with limits of their own.
/// Buckets and gates kept by the name gave the second tenant the first's limits and let one tenant's calls spend or block the other's
/// budget (FDW-9318). <see cref="KeyOf"/> is the one member that states the key, and both gateways read it here and nowhere else.
/// </para>
/// <para>
/// A limit is read at use: an entry made for other numbers than the ones the limit states now is replaced, so a changed limit applies on
/// the next call. A slot held through a replaced gate goes back to that gate when its lease ends.
/// </para>
/// </remarks>
public sealed class ConnectionLimitGates
{
    private readonly ConcurrentDictionary<string, RatedBucket> _buckets = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SizedGate> _gates = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the key a limit's bucket and gate are kept under: the id of the connection row, which is unique across tenants and so
    /// carries the tenant, and the id of the limit row, because a connection may hold several limits and each is its own budget.
    /// </summary>
    /// <param name="limit">The limit.</param>
    /// <returns>The key.</returns>
    public static string KeyOf(ConnectionLimitConfiguration limit)
        => string.Concat(limit.ConnectionConfigurationId.ToString("N"), "|", limit.Id.ToString("N"));

    /// <summary>Takes one token from the bucket of a limit at the rate and burst it states now.</summary>
    /// <param name="limit">The limit.</param>
    /// <param name="maxPerSecond">The rate the limit states.</param>
    /// <param name="burst">The burst the limit states.</param>
    /// <param name="tokensLeft">The tokens the bucket holds after the attempt.</param>
    /// <returns><see langword="true"/> when a token was taken; <see langword="false"/> when the bucket is empty. A bucket made for other numbers than these is replaced first.</returns>
    public bool TryTake(ConnectionLimitConfiguration limit, int maxPerSecond, double burst, out double tokensLeft)
    {
        var bucket = _buckets.AddOrUpdate(
            KeyOf(limit),
            _ => new RatedBucket(maxPerSecond, burst),
            (_, held) => held.MaxPerSecond == maxPerSecond && held.Burst == burst ? held : new RatedBucket(maxPerSecond, burst)).Bucket;
        var taken = bucket.TryConsume();
        tokensLeft = bucket.CurrentTokens;
        return taken;
    }

    /// <summary>Gets the concurrency gate of a limit at the count it states now.</summary>
    /// <param name="limit">The limit.</param>
    /// <param name="maxConcurrent">The count the limit states.</param>
    /// <returns>The gate, made new when the count differs from the one held; a slot taken from a replaced gate goes back to it.</returns>
    public SemaphoreSlim Gate(ConnectionLimitConfiguration limit, int maxConcurrent)
        => _gates.AddOrUpdate(
            KeyOf(limit),
            _ => new SizedGate(maxConcurrent),
            (_, held) => held.MaxConcurrent == maxConcurrent ? held : new SizedGate(maxConcurrent)).Gate;

    private sealed class RatedBucket(int maxPerSecond, double burst)
    {
        public int MaxPerSecond { get; } = maxPerSecond;

        public double Burst { get; } = burst;

        public TokenBucket Bucket { get; } = new(maxPerSecond, burst);
    }

    private sealed class SizedGate(int maxConcurrent)
    {
        public int MaxConcurrent { get; } = maxConcurrent;

        public SemaphoreSlim Gate { get; } = new(maxConcurrent, maxConcurrent);
    }
}

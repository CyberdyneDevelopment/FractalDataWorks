using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Intelligence.Logging;
using Fdw.Intelligence.Memory;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.Immutable;

namespace Fdw.Intelligence.Memory;

/// <summary>
/// In-memory implementation of the vector memory store.
/// Uses keyword matching for recall (prototype — will be replaced by vector similarity).
/// </summary>
public sealed class VectorMemoryStore : IVectorMemoryStore
{
    private readonly ConcurrentDictionary<Guid, VectorMemoryEntry> _store = new();
    private readonly ILogger<VectorMemoryStore> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="VectorMemoryStore"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    public VectorMemoryStore(ILogger<VectorMemoryStore>? logger = null)
    {
        _logger = logger ?? NullLogger<VectorMemoryStore>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    public Task<Result<VectorMemoryEntry>> Get(Guid key, CancellationToken ct = default) =>
        Task.FromResult(_store.TryGetValue(key, out var entry) ? Result<VectorMemoryEntry>.Succeeded(entry) : Result<VectorMemoryEntry>.NoValue());

    /// <inheritdoc />
    [ReturnsResultCodes]
    public Task<Result> Set(Guid key, VectorMemoryEntry value, CancellationToken ct = default)
    {
        _store[key] = value;
        IntelligenceLog<VectorMemoryStore>.MemoryRecorded(_logger, key);
        return Task.FromResult(Result.Succeeded());
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    public Task<Result> Remove(Guid key, CancellationToken ct = default)
    {
        _store.TryRemove(key, out _);
        return Task.FromResult(Result.Succeeded());
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    public Task<Result<IReadOnlyList<VectorMemoryEntry>>> Get(CancellationToken ct = default) =>
        Task.FromResult(Result<IReadOnlyList<VectorMemoryEntry>>.Succeeded(_store.Values.ToList().AsReadOnly()));

    /// <inheritdoc />
    [ReturnsResultCodes]
    public Task<Result> Record(string content, IReadOnlyDictionary<string, string>? metadata = null, CancellationToken cancellationToken = default)
    {
        var id = Guid.NewGuid();
        var entry = new VectorMemoryEntry
        {
            Id = id,
            Content = content,
            Timestamp = DateTimeOffset.UtcNow,
            Metadata = metadata ?? ImmutableDictionary<string, string>.Empty
        };

        return Set(id, entry, cancellationToken);
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    public Task<Result<IReadOnlyList<VectorMemoryEntry>>> Recall(string query, int limit = 5, CancellationToken cancellationToken = default)
    {
        var results = _store.Values
            .Where(m => m.Content.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(m => m.Timestamp)
            .Take(limit)
            .ToList()
            .AsReadOnly();

        IntelligenceLog<VectorMemoryStore>.MemoryRecalled(_logger, query, results.Count);
        return Task.FromResult(Result<IReadOnlyList<VectorMemoryEntry>>.Succeeded(results));
    }
}

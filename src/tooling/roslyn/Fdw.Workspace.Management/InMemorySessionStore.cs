using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Workspace.Roslyn.Results;

namespace Fdw.Workspace.Management;

/// <summary>
/// In-memory implementation of <see cref="IWorkspaceSessionStore"/> for testing
/// and scenarios where persistence is not required.
/// </summary>
public sealed class InMemorySessionStore : IWorkspaceSessionStore
{
    private readonly ConcurrentDictionary<Guid, WorkspaceSession> _sessions = new();
    private readonly ILogger<InMemorySessionStore> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="InMemorySessionStore"/> class.
    /// </summary>
    /// <param name="logger">Optional logger the failure of a lookup is written to.</param>
    public InMemorySessionStore(ILogger<InMemorySessionStore>? logger = null)
    {
        _logger = logger ?? NullLogger<InMemorySessionStore>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public Task<Result<bool>> Save(WorkspaceSession session, CancellationToken cancellationToken = default)
    {
        _sessions[session.Id] = session;
        return Task.FromResult(Result<bool>.Succeeded(true));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(31003)]
    public Task<Result<WorkspaceSession>> Load(Guid sessionId, CancellationToken cancellationToken = default)
    {
        if (_sessions.TryGetValue(sessionId, out var session))
            return Task.FromResult(Result<WorkspaceSession>.Succeeded(session));

        return Task.FromResult<Result<WorkspaceSession>>(Failure.From(WorkspaceResultCodes.ByName("SessionNotFound"), _logger,
            ResultDetails.Create("SessionId", sessionId)));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public Task<Result<bool>> Delete(Guid sessionId, CancellationToken cancellationToken = default)
    {
        _sessions.TryRemove(sessionId, out _);
        return Task.FromResult(Result<bool>.Succeeded(true));
    }

    /// <inheritdoc/>
    public Task<IEnumerable<SessionInfo>> List(CancellationToken cancellationToken = default)
    {
        var sessions = _sessions.Values
            .Select(s => new SessionInfo
            {
                Id = s.Id,
                OriginalWorkspaceId = s.WorkspaceId,
                SolutionPath = s.SolutionPath,
                Name = s.Name,
                SavedAt = s.SavedAt,
                SnapshotCount = s.Snapshots.Count,
                HasBaseline = s.BaselineSnapshot is not null
            })
            .OrderByDescending(s => s.SavedAt);

        return Task.FromResult<IEnumerable<SessionInfo>>(sessions.ToList());
    }

    /// <inheritdoc/>
    public Task<bool> Exists(Guid sessionId, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_sessions.ContainsKey(sessionId));
    }

    /// <summary>
    /// Clears all sessions from the store.
    /// </summary>
    public void Clear() => _sessions.Clear();

    /// <summary>
    /// Gets the number of sessions in the store.
    /// </summary>
    public int Count => _sessions.Count;
}

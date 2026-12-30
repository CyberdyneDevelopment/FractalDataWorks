using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Workspace.Roslyn.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Conventions;

namespace Fdw.Workspace.Roslyn;

/// <summary>
/// Manages multiple workspace sessions with lifecycle management including
/// persistence, sleep/wake functionality, and conversation tracking.
/// </summary>
[ExcludeFromCodeCoverage] // Excluded: requires Roslyn MSBuildWorkspace
public sealed class RoslynSessionManager : IRoslynSessionManager
{
    private readonly IRoslynWorkspaceFactory _workspaceFactory;
    private readonly ISessionStore _sessionStore;
    private readonly IProjectIndexStore _projectIndexStore;
    private readonly ILogger<RoslynSessionManager> _logger;
    private readonly ConcurrentDictionary<Guid, ManagedSessionState> _sessions = new();
    private readonly Timer _sleepTimer;
    private readonly Lock _activeLock = new();

    private Guid? _activeSessionId;
    private bool _disposed;

    /// <summary>
    /// Default sleep timeout of 5 minutes.
    /// </summary>
    [PlatformDefault]
    public static readonly TimeSpan DefaultSleepTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Initializes a new instance of the <see cref="RoslynSessionManager"/> class.
    /// </summary>
    /// <param name="workspaceFactory">Factory for creating workspaces.</param>
    /// <param name="sessionStore">Store for persisting sessions.</param>
    /// <param name="projectIndexStore">Store for project session indices.</param>
    /// <param name="logger">Optional logger.</param>
    /// <param name="sleepTimeout">Optional sleep timeout. Defaults to 5 minutes.</param>
    public RoslynSessionManager(
        IRoslynWorkspaceFactory workspaceFactory,
        ISessionStore sessionStore,
        IProjectIndexStore projectIndexStore,
        ILogger<RoslynSessionManager>? logger = null,
        TimeSpan? sleepTimeout = null)
    {
        _workspaceFactory = workspaceFactory;
        _sessionStore = sessionStore;
        _projectIndexStore = projectIndexStore;
        _logger = logger ?? NullLogger<RoslynSessionManager>.Instance;
        SleepTimeout = sleepTimeout ?? DefaultSleepTimeout;

        // Start the sleep check timer - runs every minute
        _sleepTimer = new Timer(
            _ => CheckAndSleepInactiveSessions(),
            null,
            TimeSpan.FromMinutes(1),
            TimeSpan.FromMinutes(1));
    }

    /// <inheritdoc/>
    public TimeSpan SleepTimeout { get; }

    /// <inheritdoc/>
    public Guid? ActiveSessionId
    {
        get
        {
            lock (_activeLock)
            {
                return _activeSessionId;
            }
        }
    }

    /// <inheritdoc/>
    public IRoslynWorkspace? ActiveWorkspace
    {
        get
        {
            lock (_activeLock)
            {
                if (_activeSessionId is null)
                    return null;

                if (_sessions.TryGetValue(_activeSessionId.Value, out var state))
                {
                    state.LastAccessedAt = DateTimeOffset.UtcNow;
                    return state.Workspace;
                }

                return null;
            }
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<SessionInfo>> CreateSession(
        string solutionPath,
        string description,
        string? conversationId = null,
        bool setAsActive = true,
        CancellationToken cancellationToken = default)
    {
        return CreateSession(solutionPath, description, [], conversationId, setAsActive, cancellationToken);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<SessionInfo>> CreateSession(
        string solutionPath,
        string description,
        IReadOnlyList<string> excludePatterns,
        string? conversationId = null,
        bool setAsActive = true,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrEmpty(solutionPath))
        {
            return Failure.From(WorkspaceResultCodes.ByName("SolutionPathRequired"), _logger);
        }

        var fullPath = Path.GetFullPath(solutionPath);

        if (!File.Exists(fullPath))
        {
            return Failure.From(WorkspaceResultCodes.ByName("SolutionFileNotFound"), _logger, ResultDetails.Create().With("SolutionPath", fullPath));
        }

        RoslynWorkspaceLog<RoslynSessionManager>.SessionCreating(_logger, fullPath);

        try
        {
            // Open the workspace with project filtering
            var workspace = await _workspaceFactory.CreateFromSolution(
                fullPath,
                excludePatterns ?? [],
                cancellationToken).ConfigureAwait(false);

            var now = DateTimeOffset.UtcNow;
            var sessionId = Guid.NewGuid();

            var state = new ManagedSessionState
            {
                Id = sessionId,
                SolutionPath = fullPath,
                Description = description ?? string.Empty,
                ConversationId = conversationId,
                CreatedAt = now,
                LastModifiedAt = now,
                LastAccessedAt = now,
                Workspace = workspace,
                HasPendingChanges = false,
                ExcludePatterns = excludePatterns?.ToList() ?? []
            };

            // Try to get current git commit hash for baseline
            state.BaselineCommitHash = await TryGetGitCommitHash(fullPath, cancellationToken)
                .ConfigureAwait(false);
            state.BaselineTimestamp = now;

            _sessions[sessionId] = state;

            RoslynWorkspaceLog<RoslynSessionManager>.SessionCreated(_logger, sessionId, fullPath, state.Description);

            var persistResult = await SaveSession(sessionId, cancellationToken).ConfigureAwait(false);
            if (persistResult.IsCancelled)
            {
                // The caller gets no session id from a cancel, so the session does not stay open.
                _sessions.TryRemove(sessionId, out _);
                return persistResult.PassUp<SessionInfo>();
            }

            if (setAsActive)
            {
                SetActiveSession(sessionId);
            }

            // Update project index
            var projectPath = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(projectPath))
            {
                await UpdateProjectSessionIndex(projectPath, cancellationToken).ConfigureAwait(false);
            }

            // The session is open and can be used, so a save that failed is reported beside it.
            return persistResult.IsFailure
                ? Result<SessionInfo>.Succeeded(
                    state.ToSessionInfo(),
                    [.. persistResult.Caused(RoslynWorkspaceLog<RoslynSessionManager>.SessionSaveFailed(_logger, sessionId, persistResult.CurrentMessage ?? string.Empty)).Messages])
                : Result<SessionInfo>.Succeeded(state.ToSessionInfo());
        }
        catch (Exception ex)
        {
            return Failure.From(WorkspaceResultCodes.ByName("SessionCreationFailed"), _logger, ResultDetails.Create().With("SolutionPath", fullPath).With("ErrorMessage", ex.Message));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(30000, 31005, 91000)]
    public async Task<Result<SessionInfo>> ResumeSession(
        Guid sessionId,
        bool setAsActive = true,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Check if already in memory
        if (_sessions.TryGetValue(sessionId, out var existingState))
        {
            existingState.LastAccessedAt = DateTimeOffset.UtcNow;

            if (existingState.IsSleeping)
            {
                await WakeSessionInternal(existingState, cancellationToken).ConfigureAwait(false);
            }

            if (setAsActive)
            {
                SetActiveSession(sessionId);
            }

            RoslynWorkspaceLog<RoslynSessionManager>.SessionResumed(_logger, sessionId, existingState.SolutionPath);
            return Result<SessionInfo>.Succeeded(existingState.ToSessionInfo());
        }

        // Load from store
        RoslynWorkspaceLog<RoslynSessionManager>.SessionResuming(_logger, sessionId);

        var persisted = await _sessionStore.LoadSession(sessionId, cancellationToken).ConfigureAwait(false);

        if (persisted is null)
        {
            return Failure.From(WorkspaceResultCodes.ByName("PersistedSessionNotFound"), _logger, ResultDetails.Create().With("SessionId", sessionId.ToString()));
        }

        // Verify solution still exists
        if (!File.Exists(persisted.SolutionPath))
        {
            return Failure.From(WorkspaceResultCodes.ByName("SolutionFileNotFound"), _logger, ResultDetails.Create().With("SolutionPath", persisted.SolutionPath));
        }

        try
        {
            // Open the workspace
            var workspace = await _workspaceFactory.CreateFromSolution(persisted.SolutionPath, cancellationToken)
                .ConfigureAwait(false);

            var now = DateTimeOffset.UtcNow;

            var state = new ManagedSessionState
            {
                Id = persisted.Id,
                SolutionPath = persisted.SolutionPath,
                Description = persisted.Description,
                ConversationId = persisted.ConversationId,
                CreatedAt = persisted.CreatedAt,
                LastModifiedAt = persisted.LastModifiedAt,
                LastAccessedAt = now,
                Workspace = workspace,
                HasPendingChanges = persisted.DocumentChanges.Count > 0,
                BaselineCommitHash = persisted.Baseline?.CommitHash,
                BaselineTimestamp = persisted.Baseline?.Timestamp,
                DocumentChanges = new Dictionary<string, string>(
                    persisted.DocumentChanges, StringComparer.Ordinal),
                Snapshots = persisted.Snapshots.Select(s => new SessionSnapshot
                {
                    Id = s.Id,
                    Name = s.Name,
                    Description = s.Description,
                    CreatedAt = s.CreatedAt,
                    DocumentChanges = new Dictionary<string, string>(
                        s.DocumentChanges, StringComparer.Ordinal)
                }).ToList()
            };

            _sessions[sessionId] = state;

            RoslynWorkspaceLog<RoslynSessionManager>.SessionResumed(_logger, sessionId, state.SolutionPath);

            if (setAsActive)
            {
                SetActiveSession(sessionId);
            }

            return Result<SessionInfo>.Succeeded(state.ToSessionInfo());
        }
        catch (Exception ex)
        {
            return Failure.From(WorkspaceResultCodes.ByName("SessionResumeFailed"), _logger, ResultDetails.Create().With("SessionId", sessionId.ToString()).With("ErrorMessage", ex.Message));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> SaveSession(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_sessions.TryGetValue(sessionId, out var state))
        {
            return Failure.From(WorkspaceResultCodes.ByName("SessionNotFound"), _logger, ResultDetails.Create().With("SessionId", sessionId.ToString()));
        }

        RoslynWorkspaceLog<RoslynSessionManager>.SessionSaving(_logger, sessionId);

        try
        {
            state.LastModifiedAt = DateTimeOffset.UtcNow;
            var persisted = PersistedSession.FromState(state);

            var result = await _sessionStore.SaveSession(persisted, cancellationToken).ConfigureAwait(false);

            if (result.HasSucceeded(out _))
            {
                state.HasPendingChanges = false;

                // Update project index
                var projectPath = Path.GetDirectoryName(state.SolutionPath);
                if (!string.IsNullOrEmpty(projectPath))
                {
                    await UpdateProjectSessionIndex(projectPath, cancellationToken).ConfigureAwait(false);
                }
            }

            return result;
        }
        catch (Exception ex)
        {
            return Failure.From(WorkspaceResultCodes.ByName("SessionSaveFailed"), _logger, ResultDetails.Create().With("SessionId", sessionId.ToString()).With("ErrorMessage", ex.Message));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> CloseSession(
        Guid sessionId,
        bool save = false,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_sessions.TryGetValue(sessionId, out var state))
        {
            return Failure.From(WorkspaceResultCodes.ByName("SessionNotFound"), _logger, ResultDetails.Create().With("SessionId", sessionId.ToString()));
        }

        RoslynWorkspaceLog<RoslynSessionManager>.SessionClosing(_logger, sessionId);

        if (save)
        {
            var saveResult = await SaveSession(sessionId, cancellationToken).ConfigureAwait(false);
            if (!saveResult.HasSucceeded(out _))
            {
                return saveResult;
            }
        }

        _sessions.TryRemove(sessionId, out _);

        lock (_activeLock)
        {
            if (_activeSessionId == sessionId)
            {
                _activeSessionId = null;
            }
        }

        RoslynWorkspaceLog<RoslynSessionManager>.SessionClosed(_logger, sessionId);
        return Result<bool>.Succeeded(true);
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(31003, 41000)]
    public Result<IRoslynWorkspace> GetSessionWorkspaceSync(Guid sessionId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_sessions.TryGetValue(sessionId, out var state))
        {
            return Failure.From(WorkspaceResultCodes.ByName("SessionNotFound"), _logger, ResultDetails.Create().With("SessionId", sessionId.ToString()));
        }

        if (state.IsSleeping)
        {
            RoslynWorkspaceLog<RoslynSessionManager>.SessionWaking(_logger, sessionId);
#pragma warning disable VSTHRD002 // Avoid problematic synchronous waits
            Task.Run(() => WakeSessionInternal(state, CancellationToken.None)).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
        }

        state.LastAccessedAt = DateTimeOffset.UtcNow;

        // A wake that loaded nothing leaves no workspace: the caller is told no solution is loaded, never handed a success with nothing (FDW-8862).
        return state.Workspace is { } workspace
            ? Result<IRoslynWorkspace>.Succeeded(workspace)
            : Failure.From(WorkspaceResultCodes.ByName("NoSolutionLoaded"), _logger, ResultDetails.Create().With("SessionId", sessionId.ToString()));
    }

    /// <inheritdoc/>
    public async Task<IRoslynWorkspace?> GetSessionWorkspace(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_sessions.TryGetValue(sessionId, out var state))
            return null;

        if (state.IsSleeping)
        {
            await WakeSessionInternal(state, cancellationToken).ConfigureAwait(false);
        }

        state.LastAccessedAt = DateTimeOffset.UtcNow;
        return state.Workspace;
    }

    /// <inheritdoc/>
    public bool SetActiveSession(Guid sessionId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_sessions.ContainsKey(sessionId))
            return false;

        lock (_activeLock)
        {
            _activeSessionId = sessionId;
        }

        RoslynWorkspaceLog<RoslynSessionManager>.ActiveSessionSet(_logger, sessionId);
        return true;
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(31003)]
    public async Task<Result<SessionInfo>> UpdateSessionMetadata(
        Guid sessionId,
        string? description = null,
        string? conversationId = null,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_sessions.TryGetValue(sessionId, out var state))
        {
            return Failure.From(WorkspaceResultCodes.ByName("SessionNotFound"), _logger, ResultDetails.Create().With("SessionId", sessionId.ToString()));
        }

        if (description is not null)
        {
            state.Description = description;
        }

        if (conversationId is not null)
        {
            state.ConversationId = conversationId;
        }

        state.LastModifiedAt = DateTimeOffset.UtcNow;
        state.HasPendingChanges = true;

        RoslynWorkspaceLog<RoslynSessionManager>.SessionMetadataUpdated(_logger, sessionId);

        // Update project index
        var projectPath = Path.GetDirectoryName(state.SolutionPath);
        if (!string.IsNullOrEmpty(projectPath))
        {
            await UpdateProjectSessionIndex(projectPath, cancellationToken).ConfigureAwait(false);
        }

        return Result<SessionInfo>.Succeeded(state.ToSessionInfo());
    }

    /// <inheritdoc/>
    public IReadOnlyList<SessionInfo> ListActiveSessions()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return _sessions.Values
            .Select(s => s.ToSessionInfo())
            .OrderByDescending(s => s.LastModifiedAt)
            .ToList();
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<SessionInfo>> ListPersistedSessions(
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return _sessionStore.ListSessions(cancellationToken);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> DeletePersistedSession(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // If active, close first
        if (_sessions.ContainsKey(sessionId))
        {
            var closeResult = await CloseSession(sessionId, save: false, cancellationToken).ConfigureAwait(false);

            // A close without a save fails only when the session is already gone, and its file is deleted all the same.
            closeResult.LogAndEnd(reason => RoslynWorkspaceLog<RoslynSessionManager>.SessionCloseFailed(_logger, sessionId, reason.Message));
        }

        return await _sessionStore.DeleteSession(sessionId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public bool SleepSession(Guid sessionId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_sessions.TryGetValue(sessionId, out var state))
            return false;

        if (state.IsSleeping)
            return true;

        state.Workspace = null;
        state.IsSleeping = true;

        RoslynWorkspaceLog<RoslynSessionManager>.SessionSleeping(_logger, sessionId);
        return true;
    }

    /// <inheritdoc/>
    public async Task<IRoslynWorkspace?> WakeSession(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_sessions.TryGetValue(sessionId, out var state))
            return null;

        if (!state.IsSleeping)
        {
            state.LastAccessedAt = DateTimeOffset.UtcNow;
            return state.Workspace;
        }

        await WakeSessionInternal(state, cancellationToken).ConfigureAwait(false);
        return state.Workspace;
    }

    /// <inheritdoc/>
    public void CheckAndSleepInactiveSessions()
    {
        if (_disposed)
            return;

        if (SleepTimeout >= DateTimeOffset.UtcNow - DateTimeOffset.MinValue)
            return;

        var cutoff = DateTimeOffset.UtcNow - SleepTimeout;

        foreach (var state in _sessions.Values)
        {
            if (!state.IsSleeping && state.LastAccessedAt < cutoff)
            {
                SleepSession(state.Id);
            }
        }
    }

    /// <inheritdoc/>
    public async Task UpdateProjectSessionIndex(
        string projectPath,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrEmpty(projectPath))
            return;

        RoslynWorkspaceLog<RoslynSessionManager>.ProjectIndexUpdating(_logger, projectPath);

        try
        {
            // Get all sessions for this project
            var projectSessions = _sessions.Values
                .Where(s => Path.GetDirectoryName(s.SolutionPath) is { } directory &&
                    directory.StartsWith(projectPath, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var index = new ProjectSessionIndex
            {
                Version = 1,
                ProjectPath = projectPath,
                SolutionPath = projectSessions.FirstOrDefault()?.SolutionPath,
                ActiveSessionId = _activeSessionId,
                Sessions = projectSessions
                    .Select(s => SessionIndexEntry.FromState(s))
                    .ToList()
            };

            var saveResult = await _projectIndexStore.SaveIndex(projectPath, index, cancellationToken).ConfigureAwait(false);

            // The index is made again from the sessions at the next change, and the work that asked for this one is done.
            saveResult.LogAndEnd(reason => RoslynWorkspaceLog<RoslynSessionManager>.ProjectIndexSaveFailed(_logger, projectPath, reason.Message));
        }
        catch (Exception ex)
        {
            // Log but don't fail - index update is best-effort
            RoslynWorkspaceLog<RoslynSessionManager>.ProjectIndexUpdateFailed(_logger, ex, projectPath, ex.Message);
        }
    }

    /// <inheritdoc/>
    public async Task<ProjectSessionIndex?> LoadProjectSessionIndex(
        string projectPath,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrEmpty(projectPath))
            return null;

        return await _projectIndexStore.LoadIndex(projectPath, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public SessionInfo? GetSessionInfo(Guid sessionId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_sessions.TryGetValue(sessionId, out var state))
        {
            return state.ToSessionInfo();
        }

        return null;
    }

    /// <inheritdoc/>
    public SessionInfo? FindSessionByConversationId(string conversationId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrEmpty(conversationId))
            return null;

        return FindLiveSession(conversationId);
    }

    /// <summary>
    /// The in-memory session for a conversation, or null when none is live.
    /// </summary>
    /// <remarks>
    /// Why a private method both lookups call: the asynchronous overload calling the synchronous one tripped MA0040,
    /// and handing it the token instead would have called itself (FDW-3578).
    /// </remarks>
    private SessionInfo? FindLiveSession(string conversationId)
    {
        var state = _sessions.Values
            .FirstOrDefault(s => string.Equals(s.ConversationId, conversationId, StringComparison.Ordinal));

        return state?.ToSessionInfo();
    }

    /// <inheritdoc/>
    public async Task<SessionInfo?> FindSessionByConversationId(
        string conversationId,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrEmpty(conversationId))
            return null;

        // In-memory first: a live session is authoritative over whatever was last written to disk,
        // and the common case (same process, repeat call) never touches the filesystem.
        var live = FindLiveSession(conversationId);
        if (live is not null)
            return live;

        var persisted = await _sessionStore.ListSessions(cancellationToken).ConfigureAwait(false);

        return persisted.FirstOrDefault(s =>
            string.Equals(s.ConversationId, conversationId, StringComparison.Ordinal));
    }

    private async Task WakeSessionInternal(
        ManagedSessionState state,
        CancellationToken cancellationToken)
    {
        RoslynWorkspaceLog<RoslynSessionManager>.SessionWaking(_logger, state.Id);

        var workspace = await _workspaceFactory.CreateFromSolution(
            state.SolutionPath,
            cancellationToken).ConfigureAwait(false);

        state.Workspace = workspace;
        state.IsSleeping = false;
        state.LastAccessedAt = DateTimeOffset.UtcNow;

        var projectCount = workspace.CurrentSolution.Projects.Count();
        RoslynWorkspaceLog<RoslynSessionManager>.SessionAwakened(_logger, state.Id, projectCount);
    }

    private static async Task<string?> TryGetGitCommitHash(
        string solutionPath,
        CancellationToken cancellationToken)
    {
        try
        {
            var directory = Path.GetDirectoryName(solutionPath);
            if (string.IsNullOrEmpty(directory))
                return null;

            var gitDir = FindGitDirectory(directory);
            if (gitDir is null)
                return null;

            var headPath = Path.Combine(gitDir, "HEAD");
            if (!File.Exists(headPath))
                return null;

            var headContent = await File.ReadAllTextAsync(headPath, cancellationToken).ConfigureAwait(false);
            headContent = headContent.Trim();

            // If HEAD points to a ref (branch)
            if (headContent.StartsWith("ref: ", StringComparison.Ordinal))
            {
                var refPath = Path.Combine(gitDir, headContent[5..].Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(refPath))
                {
                    return (await File.ReadAllTextAsync(refPath, cancellationToken).ConfigureAwait(false)).Trim();
                }
            }

            // HEAD is a detached commit hash
            return headContent;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        catch (Exception ex)
        {
            _ = ex.Message;
            return null;
        }
    }

    private static string? FindGitDirectory(string startPath)
    {
        var current = startPath;
        while (!string.IsNullOrEmpty(current))
        {
            var gitDir = Path.Combine(current, ".git");
            if (Directory.Exists(gitDir))
                return gitDir;

            var parent = Path.GetDirectoryName(current);
            if (string.Equals(parent, current, StringComparison.Ordinal))
                break;
            current = parent;
        }
        return null;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _sleepTimer.Dispose();
        _sessions.Clear();

        lock (_activeLock)
        {
            _activeSessionId = null;
        }
    }
}

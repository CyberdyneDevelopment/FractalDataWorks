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
/// Manages multiple Roslyn workspaces with lifecycle management including
/// caching, sleep/wake functionality, and activity tracking.
/// </summary>
[ExcludeFromCodeCoverage] // Excluded: requires Roslyn MSBuildWorkspace
public sealed class WorkspaceManager : IWorkspaceManager
{
    private readonly IRoslynWorkspaceFactory _workspaceFactory;
    private readonly ILogger<WorkspaceManager> _logger;
    private readonly ConcurrentDictionary<string, ManagedWorkspaceState> _workspaces = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _pathToId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Timer _sleepTimer;
    private readonly Lock _activeLock = new();

    private string? _activeWorkspaceId;
    private bool _disposed;

    /// <summary>
    /// Default sleep timeout of 5 minutes.
    /// </summary>
    [PlatformDefault]
    public static readonly TimeSpan DefaultSleepTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkspaceManager"/> class.
    /// </summary>
    /// <param name="workspaceFactory">Factory for creating workspaces.</param>
    /// <param name="logger">Optional logger.</param>
    /// <param name="sleepTimeout">Optional sleep timeout. Defaults to 5 minutes.</param>
    public WorkspaceManager(
        IRoslynWorkspaceFactory workspaceFactory,
        ILogger<WorkspaceManager>? logger = null,
        TimeSpan? sleepTimeout = null)
    {
        _workspaceFactory = workspaceFactory;
        _logger = logger ?? NullLogger<WorkspaceManager>.Instance;
        SleepTimeout = sleepTimeout ?? DefaultSleepTimeout;

        // Start the sleep check timer - runs every minute
        _sleepTimer = new Timer(
            _ => CheckAndSleepInactiveWorkspaces(),
            null,
            TimeSpan.FromMinutes(1),
            TimeSpan.FromMinutes(1));
    }

    /// <inheritdoc/>
    public TimeSpan SleepTimeout { get; }

    /// <inheritdoc/>
    public IRoslynWorkspace? ActiveWorkspace
    {
        get
        {
            lock (_activeLock)
            {
                if (_activeWorkspaceId is null)
                    return null;

                if (_workspaces.TryGetValue(_activeWorkspaceId, out var state))
                {
                    state.LastAccessedAt = DateTime.UtcNow;
                    return state.Workspace;
                }

                return null;
            }
        }
    }

    /// <inheritdoc/>
    public string? ActiveWorkspaceId
    {
        get
        {
            lock (_activeLock)
            {
                return _activeWorkspaceId;
            }
        }
    }

    /// <inheritdoc/>
    public async Task<(string Id, IRoslynWorkspace Workspace)> OpenSolution(
        string solutionPath,
        bool setAsActive = true,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrEmpty(solutionPath))
            throw new ArgumentNullException(nameof(solutionPath));

        // Normalize the path
        var fullPath = Path.GetFullPath(solutionPath);

        // Check if already open
        if (_pathToId.TryGetValue(fullPath, out var existingId))
        {
            if (_workspaces.TryGetValue(existingId, out var existingState))
            {
                RoslynWorkspaceLog<WorkspaceManager>.SolutionAlreadyOpen(_logger, fullPath);

                // Wake if sleeping — under the same gate as every other wake path. A second
                // load_solution for an already-open path is one of the ways two callers ended up
                // reloading one workspace at the same time.
                await existingState.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    if (existingState.IsSleeping)
                    {
                        await WakeWorkspaceInternal(existingState, cancellationToken).ConfigureAwait(false);
                    }
                }
                finally
                {
                    existingState.Gate.Release();
                }

                existingState.LastAccessedAt = DateTime.UtcNow;

                if (setAsActive)
                {
                    SetActiveWorkspace(existingId);
                }

                return (existingId, existingState.Workspace!);
            }
        }

        // Open new solution
        RoslynWorkspaceLog<WorkspaceManager>.SolutionOpening(_logger, fullPath);
        var workspace = await _workspaceFactory.CreateFromSolution(fullPath, cancellationToken).ConfigureAwait(false);

        var id = Guid.NewGuid().ToString("N");
        var state = new ManagedWorkspaceState
        {
            Id = id,
            SolutionPath = fullPath,
            Workspace = workspace,
            ProjectCount = workspace.CurrentSolution.Projects.Count(),
            LoadedAt = DateTime.UtcNow,
            LastAccessedAt = DateTime.UtcNow
        };

        _workspaces[id] = state;
        _pathToId[fullPath] = id;

        RoslynWorkspaceLog<WorkspaceManager>.SolutionOpenedWithId(_logger, fullPath, state.ProjectCount, id);

        if (setAsActive)
        {
            SetActiveWorkspace(id);
        }

        return (id, workspace);
    }

    /// <inheritdoc/>
    public async Task<IRoslynWorkspace?> GetWorkspace(
        string workspaceId,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrEmpty(workspaceId))
            return null;

        if (!_workspaces.TryGetValue(workspaceId, out var state))
            return null;

        await state.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (state.IsSleeping)
            {
                await WakeWorkspaceInternal(state, cancellationToken).ConfigureAwait(false);
            }

            state.LastAccessedAt = DateTime.UtcNow;
            return state.Workspace;
        }
        finally
        {
            state.Gate.Release();
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(31006, 41000)]
    public Result<IRoslynWorkspace> GetWorkspaceSync(string workspaceId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrEmpty(workspaceId))
        {
            return Failure.From(WorkspaceResultCodes.ByName("NoSolutionLoaded"), _logger);
        }

        if (!_workspaces.TryGetValue(workspaceId, out var state))
        {
            return Failure.From(WorkspaceResultCodes.ByName("WorkspaceNotFound"), _logger, ResultDetails.Create().With("WorkspaceId", workspaceId));
        }

#pragma warning disable VSTHRD002 // Avoid problematic synchronous waits — documented sync-over-async.
        Task.Run(async () =>
        {
            await state.Gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                if (state.IsSleeping)
                {
                    await WakeWorkspaceInternal(state, CancellationToken.None).ConfigureAwait(false);
                }
            }
            finally
            {
                state.Gate.Release();
            }
        }).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

        state.LastAccessedAt = DateTime.UtcNow;

        // A wake that loaded nothing leaves no workspace: the caller is told no solution is loaded, never handed a success with nothing (FDW-8862).
        return state.Workspace is { } workspace
            ? Result<IRoslynWorkspace>.Succeeded(workspace)
            : Failure.From(WorkspaceResultCodes.ByName("NoSolutionLoaded"), _logger, ResultDetails.Create().With("WorkspaceId", workspaceId));
    }

    /// <inheritdoc/>
    public async Task<IRoslynWorkspace?> GetWorkspaceByPath(
        string solutionPath,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrEmpty(solutionPath))
            return null;

        var fullPath = Path.GetFullPath(solutionPath);

        if (!_pathToId.TryGetValue(fullPath, out var id))
            return null;

        return await GetWorkspace(id, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public bool SetActiveWorkspace(string workspaceId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrEmpty(workspaceId))
            return false;

        if (!_workspaces.ContainsKey(workspaceId))
            return false;

        lock (_activeLock)
        {
            _activeWorkspaceId = workspaceId;
        }

        RoslynWorkspaceLog<WorkspaceManager>.ActiveWorkspaceSet(_logger, workspaceId);
        return true;
    }

    /// <inheritdoc/>
    public bool CloseWorkspace(string workspaceId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrEmpty(workspaceId))
            return false;

        if (!_workspaces.TryRemove(workspaceId, out var state))
            return false;

        _pathToId.TryRemove(state.SolutionPath, out _);

        lock (_activeLock)
        {
            if (string.Equals(_activeWorkspaceId, workspaceId, StringComparison.Ordinal))
            {
                _activeWorkspaceId = null;
            }
        }

        RoslynWorkspaceLog<WorkspaceManager>.WorkspaceClosed(_logger, state.SolutionPath, workspaceId);
        return true;
    }

    /// <inheritdoc/>
    public void CloseAll()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var ids = _workspaces.Keys.ToList();
        foreach (var id in ids)
        {
            CloseWorkspace(id);
        }

        RoslynWorkspaceLog<WorkspaceManager>.AllWorkspacesClosed(_logger);
    }

    /// <inheritdoc/>
    public IReadOnlyList<ManagedWorkspaceInfo> ListWorkspaces()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return _workspaces.Values
            .Select(s => new ManagedWorkspaceInfo(
                s.Id,
                s.SolutionPath,
                s.ProjectCount,
                !s.IsSleeping,
                s.LastAccessedAt,
                s.LoadedAt))
            .OrderByDescending(w => w.LastAccessedAt)
            .ToList();
    }

    /// <inheritdoc/>
    public bool SleepWorkspace(string workspaceId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrEmpty(workspaceId))
            return false;

        if (!_workspaces.TryGetValue(workspaceId, out var state))
            return false;

        if (!state.Gate.Wait(TimeSpan.Zero))
        {
            RoslynWorkspaceLog<WorkspaceManager>.WorkspaceSleepSkippedBusy(_logger, workspaceId);
            return false;
        }

        try
        {
            if (state.IsSleeping)
                return true; // Already sleeping

            var pending = state.Workspace!.GetChangesFromBaseline().Count;
            if (pending > 0)
            {
                RoslynWorkspaceLog<WorkspaceManager>.WorkspaceSleepRefusedPendingChanges(_logger, workspaceId, pending);
                return false;
            }

            state.Workspace = null;
            RoslynWorkspaceLog<WorkspaceManager>.WorkspaceSleeping(_logger, workspaceId, state.SolutionPath);
            return true;
        }
        finally
        {
            state.Gate.Release();
        }
    }

    /// <inheritdoc/>
    public async Task<IRoslynWorkspace?> WakeWorkspace(
        string workspaceId,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrEmpty(workspaceId))
            return null;

        if (!_workspaces.TryGetValue(workspaceId, out var state))
            return null;

        await state.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!state.IsSleeping)
            {
                state.LastAccessedAt = DateTime.UtcNow;
                return state.Workspace;
            }

            await WakeWorkspaceInternal(state, cancellationToken).ConfigureAwait(false);
            return state.Workspace;
        }
        finally
        {
            state.Gate.Release();
        }
    }

    /// <inheritdoc/>
    public void CheckAndSleepInactiveWorkspaces()
    {
        if (_disposed)
            return;

        if (SleepTimeout >= DateTime.UtcNow - DateTime.MinValue)
            return;

        var cutoff = DateTime.UtcNow - SleepTimeout;

        foreach (var state in _workspaces.Values)
        {
            if (!state.IsSleeping && state.LastAccessedAt < cutoff)
            {
                SleepWorkspace(state.Id);
            }
        }
    }

    private async Task WakeWorkspaceInternal(
        ManagedWorkspaceState state,
        CancellationToken cancellationToken)
    {
        RoslynWorkspaceLog<WorkspaceManager>.WorkspaceWaking(_logger, state.Id);

        var workspace = await _workspaceFactory.CreateFromSolution(
            state.SolutionPath,
            cancellationToken).ConfigureAwait(false);

        state.Workspace = workspace;
        state.ProjectCount = workspace.CurrentSolution.Projects.Count();
        state.LastAccessedAt = DateTime.UtcNow;

        RoslynWorkspaceLog<WorkspaceManager>.WorkspaceAwakened(_logger, state.Id, state.ProjectCount);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _sleepTimer.Dispose();
        _workspaces.Clear();
        _pathToId.Clear();

        lock (_activeLock)
        {
            _activeWorkspaceId = null;
        }
    }
}

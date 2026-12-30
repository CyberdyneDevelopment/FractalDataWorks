using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Workspace.Roslyn.Results;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Workspace.Roslyn;

/// <summary>
/// A proxy implementation of <see cref="IRoslynWorkspace"/> that delegates to the active session's
/// workspace from the session manager. This allows singleton tools to always use the current active session.
/// </summary>
/// <remarks>
/// <para>
/// This proxy is the recommended way to inject an <see cref="IRoslynWorkspace"/> into MCP tools
/// when using session-based workspace management. It automatically resolves to the workspace
/// of the currently active session.
/// </para>
/// <para>
/// When no session is active, operations return empty results or delegate to
/// a <see cref="NullRoslynWorkspace"/>.
/// </para>
/// </remarks>
[ExcludeFromCodeCoverage] // Excluded: requires Roslyn MSBuildWorkspace
public sealed class ActiveSessionProxy : IRoslynWorkspace
{
    private readonly IRoslynSessionManager _sessionManager;
    private readonly ILogger<ActiveSessionProxy> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActiveSessionProxy"/> class.
    /// </summary>
    /// <param name="sessionManager">The session manager providing workspace access.</param>
    /// <param name="logger">Optional logger for diagnostic messages.</param>
    public ActiveSessionProxy(
        IRoslynSessionManager sessionManager,
        ILogger<ActiveSessionProxy>? logger = null)
    {
        _sessionManager = sessionManager;
        _logger = logger ?? NullLogger<ActiveSessionProxy>.Instance;
    }

    /// <summary>
    /// Gets the active session's workspace as a result, allowing callers to handle failures gracefully.
    /// </summary>
    /// <returns>A result containing the workspace, or a failure message if no session is active.</returns>
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<IRoslynWorkspace> GetWorkspaceResult()
    {
        var activeId = _sessionManager.ActiveSessionId;
        if (activeId is null)
        {
            return Failure.From(WorkspaceResultCodes.ByName("NoActiveSession"), _logger);
        }

        return _sessionManager.GetSessionWorkspaceSync(activeId.Value);
    }

    /// <summary>
    /// Gets information about the active session.
    /// </summary>
    /// <returns>The active session info, or null if no session is active.</returns>
    public SessionInfo? GetActiveSessionInfo()
    {
        var activeId = _sessionManager.ActiveSessionId;
        return activeId.HasValue ? _sessionManager.GetSessionInfo(activeId.Value) : null;
    }

    /// <summary>
    /// Gets the active session ID.
    /// </summary>
    public Guid? ActiveSessionId => _sessionManager.ActiveSessionId;

    /// <summary>
    /// Checks if there is an active session.
    /// </summary>
    public bool HasActiveSession => _sessionManager.ActiveSessionId.HasValue;

    private IRoslynWorkspace GetWorkspace()
    {
        var result = GetWorkspaceResult();
        return result.HasSucceeded(out var resultValue) ? resultValue! : new NullRoslynWorkspace(result.WithoutValue(), _logger);
    }

    /// <inheritdoc/>
    public Solution CurrentSolution => GetWorkspace().CurrentSolution;

    /// <inheritdoc/>
    public Solution? BaselineSolution => GetWorkspace().BaselineSolution;

    /// <inheritdoc/>
    public Solution Current => GetWorkspace().Current;

    /// <inheritdoc/>
    public Solution? Baseline => GetWorkspace().Baseline;

    /// <inheritdoc/>
    public int SnapshotCount => GetWorkspace().SnapshotCount;

    /// <inheritdoc/>
    public bool HasChanges => GetWorkspace().HasChanges;

    /// <inheritdoc/>
    public void UpdateSolution(Solution solution) => GetWorkspace().UpdateSolution(solution);

    /// <inheritdoc/>
    public void Update(Solution state) => GetWorkspace().Update(state);

    /// <inheritdoc/>
    public void SetBaseline(Solution state) => GetWorkspace().SetBaseline(state);

    /// <inheritdoc/>
    public string CreateSnapshot(string name, string description) =>
        GetWorkspace().CreateSnapshot(name, description);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<Solution> RestoreSnapshot(string snapshotId) =>
        GetWorkspace().RestoreSnapshot(snapshotId);

    /// <inheritdoc/>
    public IEnumerable<SnapshotInfo> ListSnapshots() =>
        GetWorkspace().ListSnapshots();

    /// <inheritdoc/>
    public bool RemoveSnapshot(string snapshotId) =>
        GetWorkspace().RemoveSnapshot(snapshotId);

    /// <inheritdoc/>
    public void ClearSnapshots() => GetWorkspace().ClearSnapshots();

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, string> GetChangesFromBaseline() =>
        GetWorkspace().GetChangesFromBaseline();

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, string>? GetChangesFromSnapshot(string snapshotId) =>
        GetWorkspace().GetChangesFromSnapshot(snapshotId);

    /// <inheritdoc/>
    public void ApplyDocumentChanges(IReadOnlyDictionary<string, string> documentChanges) =>
        GetWorkspace().ApplyDocumentChanges(documentChanges);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<string>>> ApplyChanges(CancellationToken cancellationToken = default) =>
        GetWorkspace().ApplyChanges(cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<string>>> ApplyChanges(
        bool deleteRemovedFiles,
        CancellationToken cancellationToken = default) =>
        GetWorkspace().ApplyChanges(deleteRemovedFiles, cancellationToken);

    /// <inheritdoc/>
    public IReadOnlyList<ProjectInfo> GetAllProjects() =>
        GetWorkspace().GetAllProjects();

    /// <inheritdoc/>
    public IReadOnlyList<ProjectInfo> GetLoadedProjects() =>
        GetWorkspace().GetLoadedProjects();

    /// <inheritdoc/>
    public IReadOnlyList<ProjectInfo> GetExcludedProjects() =>
        GetWorkspace().GetExcludedProjects();

    /// <inheritdoc/>
    public IReadOnlyList<string> ExcludePatterns =>
        GetWorkspace().ExcludePatterns;

    /// <inheritdoc/>
    public IReadOnlyList<string> LoadDiagnostics =>
        GetWorkspace().LoadDiagnostics;

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(70000, 79999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Task<Result<ProjectInfo>> LoadProject(
        string projectName,
        CancellationToken cancellationToken = default) =>
        GetWorkspace().LoadProject(projectName, cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<ProjectInfo> UnloadProject(string projectName, bool force = false) =>
        GetWorkspace().UnloadProject(projectName, force);

    /// <inheritdoc/>
    public bool HasPendingChanges(string projectName) =>
        GetWorkspace().HasPendingChanges(projectName);

    /// <inheritdoc/>
    public void SetExcludePatterns(IReadOnlyList<string> patterns) =>
        GetWorkspace().SetExcludePatterns(patterns);
}

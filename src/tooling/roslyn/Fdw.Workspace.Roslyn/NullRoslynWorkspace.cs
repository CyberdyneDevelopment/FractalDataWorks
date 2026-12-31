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
/// A null object implementation of <see cref="IRoslynWorkspace"/> that throws helpful errors when accessed.
/// </summary>
/// <remarks>
/// This allows the MCP server to start without a solution loaded. Tools will fail gracefully
/// at execution time with a clear message to use OpenSolution first.
/// </remarks>
[ExcludeFromCodeCoverage] // Excluded: requires Roslyn MSBuildWorkspace
public sealed class NullRoslynWorkspace : IRoslynWorkspace
{
    private readonly Result _refusal;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="NullRoslynWorkspace"/> class.
    /// </summary>
    /// <param name="refusal">Why there is no workspace.</param>
    /// <param name="logger">The logger the refusals of this workspace are written to.</param>
    public NullRoslynWorkspace(Result refusal, ILogger? logger = null)
    {
        _refusal = refusal;
        _logger = logger ?? NullLogger.Instance;
    }

    private InvalidOperationException NoWorkspaceError() =>
        new($"No solution can be used: {_refusal.CurrentMessage} Use the OpenSolution tool to load a solution first.", new UnsuccessfulResultException(_refusal));

    /// <inheritdoc/>
    public Solution CurrentSolution => throw NoWorkspaceError();

    /// <inheritdoc/>
    public Solution? BaselineSolution => throw NoWorkspaceError();

    /// <inheritdoc/>
    public Solution Current => throw NoWorkspaceError();

    /// <inheritdoc/>
    public Solution? Baseline => throw NoWorkspaceError();

    /// <inheritdoc/>
    public int SnapshotCount => 0;

    /// <inheritdoc/>
    public bool HasChanges => false;

    /// <inheritdoc/>
    public void UpdateSolution(Solution solution) => throw NoWorkspaceError();

    /// <inheritdoc/>
    public void Update(Solution state) => throw NoWorkspaceError();

    /// <inheritdoc/>
    public void SetBaseline(Solution state) => throw NoWorkspaceError();

    /// <inheritdoc/>
    public string CreateSnapshot(string name, string description) => throw NoWorkspaceError();

    /// <inheritdoc/>
    [ReturnsResultCodes(41000)]
    public Result<Solution> RestoreSnapshot(string snapshotId) =>
        Failure.From(WorkspaceResultCodes.ByName("NoSolutionLoaded"), _logger);

    /// <inheritdoc/>
    public IEnumerable<SnapshotInfo> ListSnapshots() => [];

    /// <inheritdoc/>
    public bool RemoveSnapshot(string snapshotId) => false;

    /// <inheritdoc/>
    public void ClearSnapshots() { }

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, string> GetChangesFromBaseline() =>
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, string>? GetChangesFromSnapshot(string snapshotId) => null;

    /// <inheritdoc/>
    public void ApplyDocumentChanges(IReadOnlyDictionary<string, string> documentChanges) =>
        throw NoWorkspaceError();

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public Task<Result<IReadOnlyList<string>>> ApplyChanges(CancellationToken cancellationToken = default) =>
        throw NoWorkspaceError();

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public Task<Result<IReadOnlyList<string>>> ApplyChanges(
        bool deleteRemovedFiles,
        CancellationToken cancellationToken = default) =>
        throw NoWorkspaceError();

    /// <inheritdoc/>
    public IReadOnlyList<ProjectInfo> GetAllProjects() => [];

    /// <inheritdoc/>
    public IReadOnlyList<ProjectInfo> GetLoadedProjects() => [];

    /// <inheritdoc/>
    public IReadOnlyList<ProjectInfo> GetExcludedProjects() => [];

    /// <inheritdoc/>
    public IReadOnlyList<string> ExcludePatterns => [];

    /// <inheritdoc/>
    public IReadOnlyList<string> LoadDiagnostics => [];

    /// <inheritdoc/>
    [ReturnsResultCodes(41000)]
    public Task<Result<ProjectInfo>> LoadProject(
        string projectName,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<ProjectInfo>>(Failure.From(WorkspaceResultCodes.ByName("NoSolutionLoaded"), _logger));

    /// <inheritdoc/>
    [ReturnsResultCodes(41000)]
    public Result<ProjectInfo> UnloadProject(string projectName, bool force = false) =>
        Failure.From(WorkspaceResultCodes.ByName("NoSolutionLoaded"), _logger);

    /// <inheritdoc/>
    public bool HasPendingChanges(string projectName) => false;

    /// <inheritdoc/>
    public void SetExcludePatterns(IReadOnlyList<string> patterns) { }
}

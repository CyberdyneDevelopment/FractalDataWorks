using System;
using System.ComponentModel;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.DevSession.Abstractions;
using Fdw.Results;
using ModelContextProtocol.Server;

namespace Fdw.DevSession.Mcp;

/// <summary>Exposes the development-session domain as MCP tools.</summary>
/// <remarks>
/// <para>
/// This is the single front door an agent speaks to in order to get itself an isolated place to
/// work: open a session (which materializes a branch or worktree), claim the paths it intends to
/// touch, commit, and close. The tools are deliberately thin — every decision, and every refusal,
/// belongs to the domain services, so an agent driving this surface and a human driving git by
/// hand cannot diverge in behaviour.
/// </para>
/// <para>
/// Failures are returned as JSON with <c>ok:false</c> and the domain's own message rather than
/// thrown. An MCP client shows a tool error as an opaque failure, which would hide exactly the
/// information the caller needs — that its scope overlapped another strand, or that its base ref
/// does not exist.
/// </para>
/// </remarks>
[McpServerToolType]
public sealed class DevSessionToolService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
    };

    private readonly IDevSessionManager _sessions;
    private readonly IWorkspaceCoordinator _coordinator;
    private readonly IWorktreeEngine _engine;

    /// <summary>Initializes the tool service.</summary>
    public DevSessionToolService(
        IDevSessionManager sessions,
        IWorkspaceCoordinator coordinator,
        IWorktreeEngine engine)
    {
        _sessions = sessions;
        _coordinator = coordinator;
        _engine = engine;
    }

    /// <summary>Open a development session for a fix key, materializing an isolated copy. Re-opening an existing key returns the session already in flight rather than branching twice.</summary>
    [McpServerTool(Name = "devsession_open")]
    [Description("Open a development session for a fix key, materializing an isolated copy. Re-opening an existing key returns the session already in flight rather than branching twice.")]
    public async Task<string> OpenSession(
        [Description("Stable key for the FIX this session serves, e.g. a ticket id. Sessions dedupe on this.")] string key,
        [Description("Absolute path to the git repository.")] string repoPath,
        [Description("Ref to branch from. Use the checkout's LOCAL HEAD; unpushed commits are carried in.")] string baseRef,
        [Description("Name of the branch to create.")] string branchName,
        [Description("Isolation level: 'Worktree' (separate working directory) or 'Branch' (in place).")] string isolationLevel = "Worktree",
        [Description("Absolute path for the worktree. Required when isolationLevel is Worktree.")] string? worktreePath = null,
        CancellationToken cancellationToken = default)
    {
        var request = new SessionRequest(
            key,
            new IsolationRequest(repoPath, baseRef, branchName) { WorktreePath = worktreePath },
            isolationLevel);

        return Answer(await _sessions.Open(request, cancellationToken).ConfigureAwait(false), Describe);
    }

    /// <summary>Open a nested session under a parent, for a side issue handled while the parent is held.</summary>
    [McpServerTool(Name = "devsession_open_nested")]
    [Description("Open a nested session under a parent, for a side issue handled while the parent is held.")]
    public async Task<string> OpenNested(
        [Description("Id of the parent session.")] Guid parentSessionId,
        [Description("Stable key for the nested fix.")] string key,
        [Description("Absolute path to the git repository.")] string repoPath,
        [Description("Ref to branch from.")] string baseRef,
        [Description("Name of the branch to create.")] string branchName,
        [Description("Isolation level: 'Worktree' or 'Branch'.")] string isolationLevel = "Worktree",
        [Description("Absolute path for the worktree. Required when isolationLevel is Worktree.")] string? worktreePath = null,
        CancellationToken cancellationToken = default)
    {
        var request = new SessionRequest(
            key,
            new IsolationRequest(repoPath, baseRef, branchName) { WorktreePath = worktreePath },
            isolationLevel);

        return Answer(await _sessions.OpenNested(parentSessionId, request, cancellationToken).ConfigureAwait(false), Describe);
    }

    /// <summary>List every known development session and its current state.</summary>
    [McpServerTool(Name = "devsession_list")]
    [Description("List every known development session and its current state.")]
    public string ListSessions()
        => JsonSerializer.Serialize(
            new { ok = true, sessions = _sessions.List().Select(Summarize).ToArray() },
            JsonOptions);

    /// <summary>Look up one session by its id.</summary>
    [McpServerTool(Name = "devsession_get")]
    [Description("Look up one session by its id.")]
    public string GetSession(
        [Description("Id of the session.")] Guid sessionId)
    {
        return Answer(_sessions.Get(sessionId), Describe);
    }

    /// <summary>Put a session to sleep. A sleeping session is reclaimable but keeps its branch and worktree.</summary>
    [McpServerTool(Name = "devsession_sleep")]
    [Description("Put a session to sleep. A sleeping session is reclaimable but keeps its branch and worktree.")]
    public async Task<string> SleepSession(
        [Description("Id of the session.")] Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        return Answer(await _sessions.Sleep(sessionId, cancellationToken).ConfigureAwait(false), Describe);
    }

    /// <summary>Wake a sleeping session. Fails if the session was never asleep.</summary>
    [McpServerTool(Name = "devsession_wake")]
    [Description("Wake a sleeping session. Fails if the session was never asleep.")]
    public async Task<string> WakeSession(
        [Description("Id of the session.")] Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        return Answer(await _sessions.Wake(sessionId, cancellationToken).ConfigureAwait(false), Describe);
    }

    /// <summary>Close a session. Terminal: the session cannot be transitioned again, and its key becomes reusable.</summary>
    [McpServerTool(Name = "devsession_close")]
    [Description("Close a session. Terminal: the session cannot be transitioned again, and its key becomes reusable.")]
    public async Task<string> CloseSession(
        [Description("Id of the session.")] Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        return Answer(await _sessions.Close(sessionId, cancellationToken).ConfigureAwait(false), Describe);
    }

    /// <summary>Stage everything and commit inside the session's isolated copy. Fails loudly when there is nothing to commit.</summary>
    [McpServerTool(Name = "devsession_commit")]
    [Description("Stage everything and commit inside the session's isolated copy. Fails loudly when there is nothing to commit.")]
    public async Task<string> CommitSession(
        [Description("Id of the session.")] Guid sessionId,
        [Description("Commit message.")] string message,
        CancellationToken cancellationToken = default)
    {
        var session = _sessions.Get(sessionId);
        return Answer(
            session.HasSucceeded(out var sessionValue)
                ? await _engine.Commit(sessionValue!.Copy, message, cancellationToken).ConfigureAwait(false)
                : session.PassUp<string>(),
            static commit => JsonSerializer.Serialize(new { ok = true, commit }, JsonOptions));
    }

    /// <summary>Claim a non-overlapping set of paths for a strand inside a session. Refused if the paths overlap a live strand's claim.</summary>
    [McpServerTool(Name = "strand_fence")]
    [Description("Claim a non-overlapping set of paths for a strand inside a session. Refused if the paths overlap a live strand's claim.")]
    public async Task<string> FenceStrand(
        [Description("Id of the session.")] Guid sessionId,
        [Description("Identifier for this strand of work.")] string strandId,
        [Description("Repo-relative paths this strand intends to write.")] string[] paths,
        CancellationToken cancellationToken = default)
    {
        return Answer(
            await _coordinator.FenceStrand(sessionId, new ScopeRequest(strandId, paths), cancellationToken).ConfigureAwait(false),
            static claim => JsonSerializer.Serialize(
                new { ok = true, strandId = claim.StrandId, paths = claim.Paths, grantedAt = claim.GrantedAt },
                JsonOptions));
    }

    /// <summary>List the strands fenced inside a session and their states.</summary>
    [McpServerTool(Name = "strand_list")]
    [Description("List the strands fenced inside a session and their states.")]
    public async Task<string> ListStrands(
        [Description("Id of the session.")] Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        return Answer(
            await _coordinator.ListStrands(sessionId, cancellationToken).ConfigureAwait(false),
            static strands => JsonSerializer.Serialize(
                new
                {
                    ok = true,
                    strands = strands
                        .Select(s => new { strandId = s.StrandId, state = s.State.Name, paths = s.Claim.Paths })
                        .ToArray(),
                },
                JsonOptions));
    }

    /// <summary>Mark a strand reconciled, releasing its claim so those paths can be fenced again.</summary>
    [McpServerTool(Name = "strand_reconcile")]
    [Description("Mark a strand reconciled, releasing its claim so those paths can be fenced again.")]
    public async Task<string> ReconcileStrand(
        [Description("Id of the session.")] Guid sessionId,
        [Description("Identifier of the strand.")] string strandId,
        CancellationToken cancellationToken = default)
    {
        return Answer(
            await _coordinator.Reconcile(sessionId, strandId, cancellationToken).ConfigureAwait(false),
            static strand => JsonSerializer.Serialize(new { ok = true, strandId = strand.StrandId, state = strand.State.Name }, JsonOptions));
    }

    // A tool answers text, so the reason of a failure goes to the agent in that text.
    private static string Answer<T>(Result<T> result, Func<T, string> describe)
        where T : class
        => result.HasSucceeded(out var value) && value is not null ? describe(value) : Failed(result.CurrentMessage);

    private static string Describe(IDevSession session)
        => JsonSerializer.Serialize(new { ok = true, session = Summarize(session) }, JsonOptions);

    private static object Summarize(IDevSession session)
        => new
        {
            id = session.Id,
            key = session.Key,
            state = session.State.Name,
            isTerminal = session.State.IsTerminal,
            branch = session.Copy.BranchName,
            baseRef = session.Copy.BaseRef,
            repoPath = session.Copy.RepoPath,
            worktreePath = session.Copy.WorktreePath,
            isolation = session.Copy.IsolationLevelName,
            parentSessionId = session.ParentSessionId,
            openedAt = session.OpenedAt,
            lastActiveAt = session.LastActiveAt,
        };

    private static string Failed(string? message)
        => JsonSerializer.Serialize(new { ok = false, error = message }, JsonOptions);
}

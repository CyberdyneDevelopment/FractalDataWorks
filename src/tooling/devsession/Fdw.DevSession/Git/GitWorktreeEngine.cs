using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.DevSession.Abstractions;
using Fdw.DevSession.Logging;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.DevSession.Git;

/// <summary>Git-backed implementation of <see cref="IWorktreeEngine"/>.</summary>
/// <remarks>
/// <para>
/// Every operation bases work on the ref the caller names and never substitutes one. In particular
/// nothing here fetches, and nothing rewrites a caller's base ref to an <c>origin/*</c> equivalent:
/// the workspace protocol branches from the main checkout's LOCAL HEAD precisely so that local
/// commits that have not been pushed are carried into the isolated copy, and silently preferring a
/// remote ref would drop that work.
/// </para>
/// <para>
/// A git command that exits non-zero is always surfaced as a failure carrying git's own stderr. The
/// engine never infers "already done" from an error and never continues past one.
/// </para>
/// </remarks>
public sealed class GitWorktreeEngine : IWorktreeEngine
{
    private readonly IGitRunner _runner;
    private readonly ILogger<GitWorktreeEngine> _logger;

    /// <summary>Initializes the engine.</summary>
    public GitWorktreeEngine(IGitRunner runner, ILogger<GitWorktreeEngine>? logger = null)
    {
        _runner = runner;
        _logger = logger ?? NullLogger<GitWorktreeEngine>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IsolatedCopy>> CreateBranch(
        IsolationRequest request,
        CancellationToken cancellationToken = default)
    {
        var created = await Git(
            request.RepoPath,
            cancellationToken,
            "branch", request.BranchName, request.BaseRef).ConfigureAwait(false);
        if (!created.HasSucceeded(out _)) return created.PassUp<IsolatedCopy>();

        WorktreeEngineLog<GitWorktreeEngine>.BranchCreated(_logger, request.BranchName, request.BaseRef, request.RepoPath);

        return Result<IsolatedCopy>.Succeeded(new IsolatedCopy(
                request.RepoPath,
                request.BaseRef,
                request.BranchName,
                BranchIsolationName));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IsolatedCopy>> CreateWorktree(
        IsolationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.WorktreePath))
        {
            return Failure.From(WorktreeEngineLog<GitWorktreeEngine>.WorktreePathMissing(_logger, request.BranchName));
        }

        var added = await Git(
            request.RepoPath,
            cancellationToken,
            "worktree", "add", request.WorktreePath!, "-b", request.BranchName, request.BaseRef).ConfigureAwait(false);
        if (!added.HasSucceeded(out _)) return added.PassUp<IsolatedCopy>();

        WorktreeEngineLog<GitWorktreeEngine>.WorktreeCreated(_logger, request.WorktreePath!, request.BranchName, request.BaseRef);

        return Result<IsolatedCopy>.Succeeded(new IsolatedCopy(
                request.RepoPath,
                request.BaseRef,
                request.BranchName,
                WorktreeIsolationName)
            {
                WorktreePath = request.WorktreePath,
            });
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<string>> Commit(
        IsolatedCopy copy,
        string message,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(message)) throw new ArgumentException("Commit message is required.", nameof(message));

        var path = WorkingPath(copy);

        var staged = await Git(path, cancellationToken, "add", "-A").ConfigureAwait(false);
        if (!staged.HasSucceeded(out _)) return staged.PassUp<string>();

        var pending = await RawGit(path, cancellationToken, "diff", "--cached", "--quiet").ConfigureAwait(false);
        if (!pending.HasSucceeded(out var pendingValue)) return pending.PassUp<string>();
        if (pendingValue!.ExitCode == 0)
        {
            return Failure.From(WorktreeEngineLog<GitWorktreeEngine>.NothingToCommit(_logger, path));
        }

        var committed = await Git(path, cancellationToken, "commit", "-m", message).ConfigureAwait(false);
        if (!committed.HasSucceeded(out _)) return committed.PassUp<string>();

        var sha = await Git(path, cancellationToken, "rev-parse", "HEAD").ConfigureAwait(false);
        if (!sha.HasSucceeded(out var shaValue)) return sha.PassUp<string>();

        WorktreeEngineLog<GitWorktreeEngine>.Committed(_logger, shaValue!.StandardOutput, path);
        return Result<string>.Succeeded(shaValue!.StandardOutput);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<string>> Push(
        IsolatedCopy copy,
        string remote,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(remote)) throw new ArgumentException("Remote is required.", nameof(remote));

        var pushed = await Git(
            WorkingPath(copy),
            cancellationToken,
            "push", "-u", remote, copy.BranchName).ConfigureAwait(false);
        if (!pushed.HasSucceeded(out _)) return pushed.PassUp<string>();

        WorktreeEngineLog<GitWorktreeEngine>.Pushed(_logger, copy.BranchName, remote);
        return Result<string>.Succeeded(copy.BranchName);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<string>> Merge(
        string repoPath,
        string sourceBranch,
        string targetBranch,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(repoPath)) throw new ArgumentException("Repository path is required.", nameof(repoPath));
        if (string.IsNullOrWhiteSpace(sourceBranch)) throw new ArgumentException("Source branch is required.", nameof(sourceBranch));
        if (string.IsNullOrWhiteSpace(targetBranch)) throw new ArgumentException("Target branch is required.", nameof(targetBranch));

        var checkedOut = await Git(repoPath, cancellationToken, "checkout", targetBranch).ConfigureAwait(false);
        if (!checkedOut.HasSucceeded(out _)) return checkedOut.PassUp<string>();

        var merged = await Git(repoPath, cancellationToken, "merge", sourceBranch, "--no-edit").ConfigureAwait(false);
        if (!merged.HasSucceeded(out _)) return merged.PassUp<string>();

        var sha = await Git(repoPath, cancellationToken, "rev-parse", "HEAD").ConfigureAwait(false);
        if (!sha.HasSucceeded(out var shaValue)) return sha.PassUp<string>();

        WorktreeEngineLog<GitWorktreeEngine>.Merged(_logger, sourceBranch, targetBranch, repoPath);
        return Result<string>.Succeeded(shaValue!.StandardOutput);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> Remove(
        IsolatedCopy copy,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(copy.WorktreePath))
        {
            return Failure.From(WorktreeEngineLog<GitWorktreeEngine>.NotAWorktree(_logger, copy.BranchName));
        }

        var removed = await Git(
            copy.RepoPath,
            cancellationToken,
            "worktree", "remove", copy.WorktreePath!).ConfigureAwait(false);
        if (!removed.HasSucceeded(out _)) return removed.PassUp<bool>();

        WorktreeEngineLog<GitWorktreeEngine>.WorktreeRemoved(_logger, copy.WorktreePath!);
        return Result<bool>.Succeeded(true);
    }

    private const string WorktreeIsolationName = "Worktree";
    private const string BranchIsolationName = "Branch";

    private static string WorkingPath(IsolatedCopy copy)
        => string.IsNullOrWhiteSpace(copy.WorktreePath) ? copy.RepoPath : copy.WorktreePath!;

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<GitCommandResult>> Git(
        string workingDirectory,
        CancellationToken cancellationToken,
        params string[] arguments)
    {
        var result = await RawGit(workingDirectory, cancellationToken, arguments).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue)) return result;

        if (!resultValue!.IsSuccess)
        {
            return Failure.From(WorktreeEngineLog<GitWorktreeEngine>.GitFailed(
                    _logger,
                    string.Join(" ", arguments),
                    resultValue!.ExitCode,
                    resultValue!.StandardError));
        }

        return result;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<GitCommandResult>> RawGit(
        string workingDirectory,
        CancellationToken cancellationToken,
        params string[] arguments)
        => _runner.Run(workingDirectory, arguments, cancellationToken);
}

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.DevSession.Abstractions;
using Fdw.DevSession.Logging;
using Fdw.Mcp.Bus;
using Fdw.Mcp.Bus.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.DevSession.Sessions;

/// <summary>Coordinates concurrent strands working inside ONE development session.</summary>
/// <remarks>
/// <para>
/// Distinct from the session manager: that one governs whether a session exists at all (open,
/// sleep, close, dedup by fix key). This one governs concurrent work *within* a single session —
/// several strands (each a resumable agent conversation) editing non-overlapping parts of the same
/// isolated copy at the same time.
/// </para>
/// <para>
/// Fencing is advisory in the sense that nothing physically prevents a writer from ignoring its
/// claim; it is authoritative in the sense that a claim is refused rather than narrowed. Two
/// strands are never granted overlapping paths, so "who may write here" always has one answer.
/// </para>
/// </remarks>
public sealed class WorkspaceCoordinator : IWorkspaceCoordinator
{
    private readonly IDevSessionManager _sessions;
    private readonly IMcpEventBus _bus;
    private readonly ILogger<WorkspaceCoordinator> _logger;

    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, StrandInfo>> _strands = new();

    /// <summary>Initializes the coordinator.</summary>
    public WorkspaceCoordinator(
        IDevSessionManager sessions,
        IMcpEventBus bus,
        ILogger<WorkspaceCoordinator>? logger = null)
    {
        _sessions = sessions;
        _bus = bus;
        _logger = logger ?? NullLogger<WorkspaceCoordinator>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(42050, 42051)]
    [ReturnsResultCodeRange(90000, 99999)]
    public async Task<Result<ScopeClaim>> FenceStrand(
        Guid sessionId,
        ScopeRequest request,
        CancellationToken cancellationToken = default)
    {
        var session = _sessions.Get(sessionId);
        if (!session.HasSucceeded(out _)) return session.PassUp<ScopeClaim>();

        if (request.Paths.Count == 0)
        {
            return Failure.From(WorkspaceCoordinatorLog<WorkspaceCoordinator>.EmptyScope(_logger, request.StrandId));
        }

        var active = ActiveState();
        if (active is null)
        {
            return Failure.From(WorkspaceCoordinatorLog<WorkspaceCoordinator>.StrandStateNotRegistered(_logger, ActiveStateName));
        }

        var forSession = _strands.GetOrAdd(sessionId, _ => new ConcurrentDictionary<string, StrandInfo>(StringComparer.OrdinalIgnoreCase));

        if (forSession.ContainsKey(request.StrandId))
        {
            return Failure.From(WorkspaceCoordinatorLog<WorkspaceCoordinator>.StrandAlreadyFenced(_logger, request.StrandId, sessionId));
        }

        var conflict = forSession.Values.FirstOrDefault(existing =>
            !existing.State.IsTerminal && ScopePaths.Overlap(existing.Claim.Paths, request.Paths));
        if (conflict is not null)
        {
            return Failure.From(WorkspaceCoordinatorLog<WorkspaceCoordinator>.ScopeOverlap(_logger, request.StrandId, conflict.StrandId));
        }

        var claim = new ScopeClaim(request.StrandId, sessionId, request.Paths, DateTimeOffset.UtcNow);

        if (!forSession.TryAdd(request.StrandId, new StrandInfo(request.StrandId, claim, active)))
        {
            return Failure.From(WorkspaceCoordinatorLog<WorkspaceCoordinator>.StrandAlreadyFenced(_logger, request.StrandId, sessionId));
        }

        WorkspaceCoordinatorLog<WorkspaceCoordinator>.StrandFenced(_logger, request.StrandId, sessionId, request.Paths.Count);
        await Publish(sessionId, request.StrandId, DevSessionTopics.StrandFenced, cancellationToken).ConfigureAwait(false);

        return Result<ScopeClaim>.Succeeded(claim);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Task<Result<IReadOnlyList<StrandInfo>>> ListStrands(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        var session = _sessions.Get(sessionId);
        if (!session.HasSucceeded(out _))
        {
            return Task.FromResult(session.PassUp<IReadOnlyList<StrandInfo>>());
        }

        IReadOnlyList<StrandInfo> strands = _strands.TryGetValue(sessionId, out var forSession)
            ? forSession.Values.ToArray()
            : [];

        return Task.FromResult(Result<IReadOnlyList<StrandInfo>>.Succeeded(strands));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Route(
        Guid sessionId,
        StrandInfo strand,
        CancellationToken cancellationToken = default)
    {
        var session = _sessions.Get(sessionId);
        if (!session.HasSucceeded(out var sessionValue)) return session.PassUp();

        var handler = StrandHandlers.All().FirstOrDefault(h => h.CanHandle(strand));
        if (handler is null)
        {
            return Failure.From(WorkspaceCoordinatorLog<WorkspaceCoordinator>.NoHandlerForStrand(_logger, strand.StrandId));
        }

        var handled = await handler.Handle(sessionValue!, strand, cancellationToken).ConfigureAwait(false);
        if (!handled.IsSuccess) return handled;

        WorkspaceCoordinatorLog<WorkspaceCoordinator>.StrandRouted(_logger, strand.StrandId, handler.Name);
        await Publish(sessionId, strand.StrandId, DevSessionTopics.StrandRouted, cancellationToken).ConfigureAwait(false);

        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodes(42054)]
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public async Task<Result<StrandInfo>> Reconcile(
        Guid sessionId,
        string strandId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(strandId)) throw new ArgumentException("Strand id is required.", nameof(strandId));

        var session = _sessions.Get(sessionId);
        if (!session.HasSucceeded(out _)) return session.PassUp<StrandInfo>();

        if (!_strands.TryGetValue(sessionId, out var forSession)
            || !forSession.TryGetValue(strandId, out var strand))
        {
            return Failure.From(WorkspaceCoordinatorLog<WorkspaceCoordinator>.StrandNotFound(_logger, strandId, sessionId));
        }

        if (strand.State.IsTerminal)
        {
            return Failure.From(WorkspaceCoordinatorLog<WorkspaceCoordinator>.StrandIsTerminal(_logger, strandId, strand.State.Name));
        }

        var reconciled = StrandStates.ByName(ReconciledStateName);
        if (reconciled == StrandStates.NotFound)
        {
            return Failure.From(WorkspaceCoordinatorLog<WorkspaceCoordinator>.StrandStateNotRegistered(_logger, ReconciledStateName));
        }

        var updated = new StrandInfo(strand.StrandId, strand.Claim, reconciled);
        forSession[strandId] = updated;

        WorkspaceCoordinatorLog<WorkspaceCoordinator>.StrandReconciled(_logger, strandId, sessionId);
        await Publish(sessionId, strandId, DevSessionTopics.StrandReconciled, cancellationToken).ConfigureAwait(false);

        return Result<StrandInfo>.Succeeded(updated);
    }

    private const string ActiveStateName = "Active";
    private const string ReconciledStateName = "Reconciled";

    private static IStrandState? ActiveState()
        => StrandStates.ByName(ActiveStateName) == StrandStates.NotFound
            ? null
            : StrandStates.ByName(ActiveStateName);

    private async Task Publish(Guid sessionId, string strandId, string leaf, CancellationToken cancellationToken)
    {
        var entry = new SessionLedgerEntry(sessionId, leaf, DateTimeOffset.UtcNow)
        {
            StrandId = strandId,
        };

        await _bus.Publish(
            new McpEventDraft(
                DevSessionTopics.For(sessionId, leaf),
                sessionId,
                null,
                ViewIntents.ByName("Silent"),
                nameof(SessionLedgerEntry),
                new ReadOnlyMemory<byte>(JsonSerializer.SerializeToUtf8Bytes(entry))),
            cancellationToken).ConfigureAwait(false);
    }
}

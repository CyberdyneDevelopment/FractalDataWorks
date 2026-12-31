using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Text;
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

/// <summary>Opens, suspends and closes development sessions.</summary>
/// <remarks>
/// <para>
/// A session is keyed to the FIX, not the worker. Humans are expensive to spawn and carry durable
/// intent; agents are cheap to spawn and carry none — so the warm context and the intent ledger
/// attach to the work itself, and either kind of worker can pick it up. That is why
/// <see cref="Open"/> deduplicates by <see cref="SessionRequest.Key"/> and returns the existing
/// session rather than materializing a second isolated copy for the same fix.
/// </para>
/// <para>
/// The in-memory registry is a cache, not the system of record: the durable state of a session is
/// its branch and worktree on disk, and its history is the ledger replayed from
/// <see cref="IMcpEventBus"/>. Reconstructing the registry from those two sources after a restart
/// is a separate cut and is deliberately not faked here — nothing in this class pretends a session
/// survives the process.
/// </para>
/// </remarks>
public sealed class DevSessionManager : IDevSessionManager
{
    private readonly IWorktreeEngine _engine;
    private readonly IMcpEventBus _bus;
    private readonly ILogger<DevSessionManager> _logger;
    private readonly ConcurrentDictionary<Guid, DevSession> _sessions = new();

    /// <summary>Initializes the manager.</summary>
    public DevSessionManager(
        IWorktreeEngine engine,
        IMcpEventBus bus,
        ILogger<DevSessionManager>? logger = null)
    {
        _engine = engine;
        _bus = bus;
        _logger = logger ?? NullLogger<DevSessionManager>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IDevSession>> Open(
        SessionRequest request,
        CancellationToken cancellationToken = default)
        => OpenCore(request, parentSessionId: null, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDevSession>> OpenNested(
        Guid parentSessionId,
        SessionRequest request,
        CancellationToken cancellationToken = default)
    {
        var parent = Get(parentSessionId);
        if (!parent.HasSucceeded(out _)) return parent;

        return await OpenCore(request, parentSessionId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodes(32030)]
    public Result<IDevSession> Get(Guid sessionId)
        => _sessions.TryGetValue(sessionId, out var session)
            ? Result<IDevSession>.Succeeded(session)
            : Failure.From(DevSessionManagerLog<DevSessionManager>.SessionNotFoundById(_logger, sessionId));

    /// <inheritdoc />
    [ReturnsResultCodes(32031)]
    public Result<IDevSession> Get(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Key is required.", nameof(key));

        var match = FindLiveByKey(key);
        return match is null
            ? Failure.From(DevSessionManagerLog<DevSessionManager>.SessionNotFoundByKey(_logger, key))
            : Result<IDevSession>.Succeeded(match);
    }

    /// <inheritdoc />
    public IReadOnlyList<IDevSession> List() => _sessions.Values.ToArray();

    /// <inheritdoc />
    [ReturnsResultCodes(32030, 92036)]
    [ReturnsResultCodeRange(42033, 42034)]
    public Task<Result<IDevSession>> Sleep(Guid sessionId, CancellationToken cancellationToken = default)
        => Transition(sessionId, SleepingStateName, DevSessionTopics.Slept, "slept", cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodes(32030, 92036)]
    [ReturnsResultCodeRange(42033, 42034)]
    public Task<Result<IDevSession>> Wake(Guid sessionId, CancellationToken cancellationToken = default)
        => Transition(sessionId, OpenStateName, DevSessionTopics.Woke, "woken", cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodes(32030, 92036)]
    [ReturnsResultCodeRange(42033, 42034)]
    public Task<Result<IDevSession>> Close(Guid sessionId, CancellationToken cancellationToken = default)
        => Transition(sessionId, DoneStateName, DevSessionTopics.Closed, "closed", cancellationToken);

    private const string OpenStateName = "Open";
    private const string SleepingStateName = "Sleeping";
    private const string DoneStateName = "Done";

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IDevSession>> OpenCore(
        SessionRequest request,
        Guid? parentSessionId,
        CancellationToken cancellationToken)
    {
        var existing = FindLiveByKey(request.Key);
        if (existing is not null)
        {
            DevSessionManagerLog<DevSessionManager>.SessionReused(_logger, existing.Id, request.Key);
            return Result<IDevSession>.Succeeded(existing);
        }

        var isolationLevel = IsolationLevels.ByName(request.IsolationLevelName);
        if (isolationLevel == IsolationLevels.NotFound)
        {
            return Failure.From(DevSessionManagerLog<DevSessionManager>.UnknownIsolationLevel(_logger, request.IsolationLevelName));
        }

        var openState = SessionStates.ByName(OpenStateName);
        if (openState == SessionStates.NotFound)
        {
            return Failure.From(DevSessionManagerLog<DevSessionManager>.StateNotRegistered(_logger, OpenStateName));
        }

        var materialized = await isolationLevel
            .Materialize(_engine, request.Isolation, cancellationToken)
            .ConfigureAwait(false);
        if (!materialized.HasSucceeded(out var materializedValue))
        {
            return materialized.PassUp<IDevSession>();
        }

        var session = new DevSession(
            Guid.NewGuid(),
            request.Key,
            materializedValue!,
            openState,
            DateTimeOffset.UtcNow,
            parentSessionId);
        _sessions[session.Id] = session;

        if (parentSessionId is null)
        {
            DevSessionManagerLog<DevSessionManager>.SessionOpened(_logger, session.Id, session.Key, session.Copy.BranchName);
            await PublishLifecycle(session, DevSessionTopics.Opened, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            DevSessionManagerLog<DevSessionManager>.NestedSessionOpened(_logger, session.Id, parentSessionId.Value, session.Key);
            await PublishLifecycle(session, DevSessionTopics.NestedOpened, cancellationToken).ConfigureAwait(false);
        }

        return Result<IDevSession>.Succeeded(session);
    }

    [ReturnsResultCodes(32030, 92036)]
    [ReturnsResultCodeRange(42033, 42034)]
    private async Task<Result<IDevSession>> Transition(
        Guid sessionId,
        string targetStateName,
        string topicLeaf,
        string attemptedOperation,
        CancellationToken cancellationToken)
    {
        if (!_sessions.TryGetValue(sessionId, out var session))
        {
            return Failure.From(DevSessionManagerLog<DevSessionManager>.SessionNotFoundById(_logger, sessionId));
        }

        if (session.State.IsTerminal)
        {
            return Failure.From(DevSessionManagerLog<DevSessionManager>.SessionIsTerminal(_logger, sessionId, session.State.Name, attemptedOperation));
        }

        if (string.Equals(targetStateName, OpenStateName, StringComparison.Ordinal)
            && !string.Equals(session.State.Name, SleepingStateName, StringComparison.Ordinal))
        {
            return Failure.From(DevSessionManagerLog<DevSessionManager>.InvalidTransition(_logger, sessionId, session.State.Name, attemptedOperation));
        }

        var targetState = SessionStates.ByName(targetStateName);
        if (targetState == SessionStates.NotFound)
        {
            return Failure.From(DevSessionManagerLog<DevSessionManager>.StateNotRegistered(_logger, targetStateName));
        }

        var previousStateName = session.State.Name;
        session.TransitionTo(targetState, DateTimeOffset.UtcNow);
        DevSessionManagerLog<DevSessionManager>.SessionTransitioned(_logger, sessionId, previousStateName, targetState.Name);

        await PublishLifecycle(session, topicLeaf, cancellationToken).ConfigureAwait(false);

        return Result<IDevSession>.Succeeded(session);
    }

    private async Task PublishLifecycle(DevSession session, string leaf, CancellationToken cancellationToken)
    {
        var entry = new SessionLedgerEntry(session.Id, leaf, session.LastActiveAt)
        {
            Detail = session.Copy.BranchName,
        };

        await _bus.Publish(
            new McpEventDraft(
                DevSessionTopics.For(session.Id, leaf),
                session.Id,
                null,
                ViewIntents.ByName("Silent"),
                nameof(SessionLedgerEntry),
                new ReadOnlyMemory<byte>(JsonSerializer.SerializeToUtf8Bytes(entry))),
            cancellationToken).ConfigureAwait(false);
    }

    private DevSession? FindLiveByKey(string key)
        => _sessions.Values.FirstOrDefault(s =>
            string.Equals(s.Key, key, StringComparison.Ordinal) && !s.State.IsTerminal);
}

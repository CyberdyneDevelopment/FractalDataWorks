using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Flow;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The stream of a host: a piece of a run with an open queue goes there, any other is written at once by <see cref="RunStream"/>. A run has a queue while its steps run, on a host that
/// registers <see cref="IRunPieceFailures"/>.
/// </summary>
public sealed class QueuedRunStream : IQueuedRunStream
{
    private readonly RunStream _direct;
    private readonly RunPieceQueues _queues;
    private readonly IRunPieceFailures? _failures;
    private readonly ILogger<QueuedRunStream> _logger;

    /// <summary>Initializes a new instance of the <see cref="QueuedRunStream"/> class.</summary>
    /// <param name="direct">Writes and reads the pieces.</param>
    /// <param name="queues">The queues of the runs of this host.</param>
    /// <param name="failures">Answers for a piece that cannot be written; without it no run has a queue.</param>
    /// <param name="logger">The logger.</param>
    public QueuedRunStream(RunStream direct, RunPieceQueues queues, IRunPieceFailures? failures = null, ILogger<QueuedRunStream>? logger = null)
    {
        _direct = direct;
        _queues = queues;
        _failures = failures;
        _logger = logger ?? NullLogger<QueuedRunStream>.Instance;
    }

    /// <summary>Opens the queue of a run whose steps start now.</summary>
    /// <param name="executionId">The run.</param>
    /// <param name="settings">What the queue holds and how long it is waited for.</param>
    /// <returns>The queue, which its opener disposes when the steps have ended; <see langword="null"/> for a host that answers for no failed piece.</returns>
    internal RunPieceQueue? Open(Guid executionId, RunPieceQueueSettings settings) =>
        _failures is { } failures ? _queues.Open(executionId, closed => new RunPieceQueue(_direct, failures, settings, closed, _logger)) : null;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Write(FlowRunIdentity identity, string kind, string? step, string? text, CancellationToken cancellationToken = default) =>
        Write(new RunPieceToWrite(identity, kind, step, text), cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> WriteForPersonAlone(FlowRunIdentity identity, string kind, string? step, string? text, CancellationToken cancellationToken = default) =>
        Write(new RunPieceToWrite(identity, kind, step, text, ForPersonAlone: true), cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Write(RunPieceToWrite piece, CancellationToken cancellationToken)
    {
        if (piece.Identity.PersonId is not null && _queues.Of(piece.Identity.ExecutionId) is { } queue
            && await queue.Take(piece, cancellationToken).ConfigureAwait(false) is { } taken)
        {
            return taken;
        }

        return await piece.To(_direct, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Settled(Guid executionId, CancellationToken cancellationToken = default) =>
        _queues.Of(executionId) is { } queue ? queue.Settled(cancellationToken) : Task.FromResult(Result.Succeeded());

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<RunStreamPiece>>> ReadAfter(
        Guid tenantId, Guid person, Guid executionId, long afterSequence, int? take, CancellationToken cancellationToken = default)
    {
        // Why a wait that failed fails the read: a run that reads what it has said would otherwise say it again.
        var settled = await Settled(executionId, cancellationToken).ConfigureAwait(false);
        if (!settled.IsSuccess)
        {
            return settled.PassUp<IReadOnlyList<RunStreamPiece>>();
        }

        return await _direct.ReadAfter(tenantId, person, executionId, afterSequence, take, cancellationToken).ConfigureAwait(false);
    }
}

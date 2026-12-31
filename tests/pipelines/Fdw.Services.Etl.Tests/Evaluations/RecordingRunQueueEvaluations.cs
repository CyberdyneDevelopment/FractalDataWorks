using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;

namespace Fdw.Services.Etl.Tests.Evaluations;

/// <summary>
/// Evaluations of the run queue (FDW-9495) that keep every subject they are told of and every subject they are asked about, judge nothing, and hold the matches a scenario states.
/// </summary>
internal sealed class RecordingRunQueueEvaluations : IEvaluations<RunQueue>
{
    public Task<Result<IReadOnlyCollection<Guid>>> AttachedAmong(
        IEvaluationSubjectKind attachedAt, IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<IReadOnlyCollection<Guid>>>(Result<IReadOnlyCollection<Guid>>.Succeeded(subjectIds));

    /// <summary>Gets the subjects judged, in the order they were told of.</summary>
    public List<RunQueue> Judged { get; } = [];

    /// <summary>Gets the subjects asked about at admission.</summary>
    public List<RunQueue> Asked { get; } = [];

    /// <summary>Gets the matches every admission question answers.</summary>
    public List<EvaluationMatch> Held { get; } = [];

    /// <summary>Gets or sets the name of a subject whose judgment throws, standing in for evaluations that cannot be reached.</summary>
    public string? ThrowsFor { get; set; }

    /// <inheritdoc/>
    public Task<Result<EvaluationReport>> Judge(RunQueue subject, CancellationToken cancellationToken = default)
    {
        Judged.Add(subject);
        return string.Equals(subject.Name, ThrowsFor, StringComparison.Ordinal)
            ? throw new InvalidOperationException("source unreachable")
            : Task.FromResult(Result<EvaluationReport>.Succeeded(new EvaluationReport(0, [], [])));
    }

    /// <inheritdoc/>
    public Task<Result<EvaluationReport>> Judge(RunQueue subject, IReadOnlyList<Evaluation<RunQueue>> evaluations, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The waiting runs are judged against the evaluations attached where they wait.");

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<Evaluation<RunQueue>>>> Attached(
        RunQueue subject, IEvaluationSubjectKind attachedAt, Guid attachedTo, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The waiting runs read no evaluations attached elsewhere.");

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<EvaluationMatch>>> Holds(RunQueue subject, CancellationToken cancellationToken = default)
    {
        Asked.Add(subject);
        return Task.FromResult(Result<IReadOnlyList<EvaluationMatch>>.Succeeded([.. Held]));
    }

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<EvaluationMatch>>> Holds(RunQueue subject, IReadOnlyList<Evaluation<RunQueue>> evaluations, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The gate holds no evaluations of its own.");
}

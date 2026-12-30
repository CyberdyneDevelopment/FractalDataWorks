using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>
/// Decides what a run does when a piece of its stream could not be written. A host that registers one lets its runs write their pieces in the background, in order, so no step waits for
/// one. A host that registers none keeps the rule of FDW-6140: each step waits for its pieces, and one that cannot be written fails the step.
/// </summary>
public interface IRunPieceFailures
{
    /// <summary>Answers what the run does about a piece that could not be written.</summary>
    /// <param name="failure">The run, the piece and why it could not be written.</param>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <returns>One of <see cref="RunPieceAnswers"/>; a failure stops the run, since nobody decided that it may go on.</returns>
    /// <remarks>The pieces made after this one wait for the answer, so a host that answers "try again" spaces the attempts here and ends them by <see cref="RunPieceFailure.Attempt"/>.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IRunPieceAnswer>> Answer(RunPieceFailure failure, CancellationToken cancellationToken = default);
}

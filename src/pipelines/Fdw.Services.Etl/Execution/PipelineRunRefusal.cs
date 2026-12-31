using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Why a run is refused before it runs (FDW-6631): the code the record is closed with and the message that says why.
/// </summary>
/// <param name="Reason">The outcome the run is closed with, an option of <see cref="PipelineRunOutcomes"/>.</param>
/// <param name="Message">The message that says why it was refused.</param>
internal sealed record PipelineRunRefusal(IPipelineRunOutcome Reason, string Message)
{
    /// <summary>Initializes a new instance of the <see cref="PipelineRunRefusal"/> class from a failure.</summary>
    /// <param name="reason">The outcome the run is closed with.</param>
    /// <param name="refused">The failure whose reason the run's record keeps (<see cref="FailureRecordText"/>).</param>
    public PipelineRunRefusal(IPipelineRunOutcome reason, Result refused)
        : this(reason, FailureRecordText.Of(refused))
    {
    }
}

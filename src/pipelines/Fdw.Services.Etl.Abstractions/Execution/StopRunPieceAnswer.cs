using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>The run ends as failed with the reason the piece could not be written.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(RunPieceAnswers), "Stop")]
public sealed class StopRunPieceAnswer : RunPieceAnswerBase
{
    /// <summary>Initializes a new instance of the <see cref="StopRunPieceAnswer"/> class.</summary>
    public StopRunPieceAnswer()
        : base(3, "Stop", writesAgain: false, stopsTheRun: true)
    {
    }
}

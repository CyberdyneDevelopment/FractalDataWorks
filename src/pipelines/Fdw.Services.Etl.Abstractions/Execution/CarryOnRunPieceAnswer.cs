using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>The run goes on without the piece: whoever follows the run does not see it.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(RunPieceAnswers), "CarryOn")]
public sealed class CarryOnRunPieceAnswer : RunPieceAnswerBase
{
    /// <summary>Initializes a new instance of the <see cref="CarryOnRunPieceAnswer"/> class.</summary>
    public CarryOnRunPieceAnswer()
        : base(1, "CarryOn", writesAgain: false, stopsTheRun: false)
    {
    }
}

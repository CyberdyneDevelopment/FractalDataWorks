using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>The same piece is written once more; the host is asked again if that fails too.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(RunPieceAnswers), "TryAgain")]
public sealed class TryAgainRunPieceAnswer : RunPieceAnswerBase
{
    /// <summary>Initializes a new instance of the <see cref="TryAgainRunPieceAnswer"/> class.</summary>
    public TryAgainRunPieceAnswer()
        : base(2, "TryAgain", writesAgain: true, stopsTheRun: false)
    {
    }
}

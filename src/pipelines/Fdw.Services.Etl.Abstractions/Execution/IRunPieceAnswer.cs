using Fdw.Collections;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>What a run does about a piece of its stream that could not be written: one of <see cref="RunPieceAnswers"/>.</summary>
public interface IRunPieceAnswer : ITypeOption<int, RunPieceAnswerBase>
{
    /// <summary>Gets whether the same piece is written once more, before any piece made after it.</summary>
    bool WritesAgain { get; }

    /// <summary>Gets whether the run ends: no further step starts and no further piece is written.</summary>
    bool StopsTheRun { get; }
}

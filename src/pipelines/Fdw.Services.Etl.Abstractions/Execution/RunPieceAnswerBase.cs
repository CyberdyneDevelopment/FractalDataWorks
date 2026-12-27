using Fdw.Collections;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>Base of the <see cref="RunPieceAnswers"/> options.</summary>
public abstract class RunPieceAnswerBase : TypeOptionBase<RunPieceAnswerBase>, IRunPieceAnswer
{
    /// <summary>Initializes a new instance of the <see cref="RunPieceAnswerBase"/> class.</summary>
    /// <param name="id">The option's id, unique in the collection.</param>
    /// <param name="name">The option's name.</param>
    /// <param name="writesAgain">Whether the same piece is written once more.</param>
    /// <param name="stopsTheRun">Whether the run ends.</param>
    protected RunPieceAnswerBase(int id, string name, bool writesAgain, bool stopsTheRun)
        : base(id, name)
    {
        WritesAgain = writesAgain;
        StopsTheRun = stopsTheRun;
    }

    /// <inheritdoc />
    public bool WritesAgain { get; }

    /// <inheritdoc />
    public bool StopsTheRun { get; }
}

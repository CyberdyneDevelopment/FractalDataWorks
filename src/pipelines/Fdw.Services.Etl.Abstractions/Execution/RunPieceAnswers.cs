using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>What a host may answer when a piece of a run's stream could not be written: carry on without it, write it again, or stop the run.</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(RunPieceAnswerBase), typeof(IRunPieceAnswer), typeof(RunPieceAnswers))]
public abstract partial class RunPieceAnswers : TypeCollectionBase<RunPieceAnswerBase, IRunPieceAnswer>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}

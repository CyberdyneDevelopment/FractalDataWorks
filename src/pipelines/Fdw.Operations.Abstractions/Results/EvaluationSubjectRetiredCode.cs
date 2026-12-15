using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>An evaluation was attached to a subject that was retired or deleted: {Kind} '{Subject}' is no longer current (FDW-6221).</summary>
/// <remarks>
/// A subject that is gone is a different answer from one that was never there (<c>EvaluationSubjectNotFound</c>). Evaluations a subject already carries when it is
/// retired stay readable and can be detached.
/// </remarks>
[TypeOption(typeof(OperationsResultCodes), "EvaluationSubjectRetired", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationSubjectRetiredCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationSubjectRetiredCode"/> class.</summary>
    public EvaluationSubjectRetiredCode()
        : base(
            41005,
            "EvaluationSubjectRetired",
            ResultSeverities.ByName("Error"),
            "The {Kind} '{Subject}' was retired, so evaluation '{Evaluation}' cannot be attached to it",
            isRetryable: false)
    {
    }
}

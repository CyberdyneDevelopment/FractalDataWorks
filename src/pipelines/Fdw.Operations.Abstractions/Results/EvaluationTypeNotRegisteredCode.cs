using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>A stored evaluation states an Implementation no registered evaluation type has (FDW-9546): the host lacks the package of that type.</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationTypeNotRegistered", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationTypeNotRegisteredCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationTypeNotRegisteredCode"/> class.</summary>
    public EvaluationTypeNotRegisteredCode()
        : base(
            60010,
            "EvaluationTypeNotRegistered",
            ResultSeverities.ByName("Critical"),
            "Evaluation '{Evaluation}' is stored with the type '{EvaluationType}', which no evaluation type registered in this host has; register the package of that type",
            isRetryable: false)
    {
    }
}

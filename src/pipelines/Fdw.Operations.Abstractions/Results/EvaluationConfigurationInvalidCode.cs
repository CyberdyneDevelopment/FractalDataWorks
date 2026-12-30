using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>A request states a configuration its evaluation type cannot read (FDW-9546): a member the type does not take, a required member left out, or a value of the wrong kind.</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationConfigurationInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationConfigurationInvalidCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationConfigurationInvalidCode"/> class.</summary>
    public EvaluationConfigurationInvalidCode()
        : base(
            20020,
            "EvaluationConfigurationInvalid",
            ResultSeverities.ByName("Error"),
            "Evaluation '{Evaluation}' of type '{EvaluationType}': the configuration member '{Member}' {Reason}",
            isRetryable: false)
    {
    }
}

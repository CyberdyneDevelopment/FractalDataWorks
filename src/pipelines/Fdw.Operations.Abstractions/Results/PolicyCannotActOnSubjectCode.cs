using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>A rule's policy is of a type that acts on none of the subjects the evaluation judges (FDW-9493, FDW-9546).</summary>
[TypeOption(typeof(OperationsResultCodes), "PolicyCannotActOnSubject", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PolicyCannotActOnSubjectCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PolicyCannotActOnSubjectCode"/> class.</summary>
    public PolicyCannotActOnSubjectCode()
        : base(
            20023,
            "PolicyCannotActOnSubject",
            ResultSeverities.ByName("Error"),
            "The policy '{Policy}' of type '{PolicyType}' cannot act on what evaluation '{Evaluation}' judges ({Judges}); its type acts on {ActsOn}",
            isRetryable: false)
    {
    }
}

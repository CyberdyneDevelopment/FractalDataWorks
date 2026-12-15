using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Descriptions.Abstractions;

/// <summary>An evaluation's description: what the evaluation judges and what it does, in the words of whoever made it (FDW-7205). Read by whoever holds <c>evaluations:read</c>, the permission the evaluation routes ask. The evaluation is the thing described, so the type has no owner: an evaluation is removed with its own descriptions.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DescriptionTypes), OptionName)]
public sealed class EvaluationDescriptionType : DescriptionTypeBase
{
    /// <summary>The type's name, which the evaluation provider writes and reads its descriptions under.</summary>
    public const string OptionName = "Evaluation";

    /// <summary>Initializes a new instance of the <see cref="EvaluationDescriptionType"/> class.</summary>
    public EvaluationDescriptionType()
        : base(OptionName, "evaluations:read", hasOwner: false)
    {
    }
}

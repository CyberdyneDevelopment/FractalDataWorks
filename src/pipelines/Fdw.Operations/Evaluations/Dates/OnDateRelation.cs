using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>The moment of what is judged falls in the same unit as the evaluation's moment.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DateRelations), "On")]
public sealed class OnDateRelation : DateRelationBase
{
    /// <summary>Initializes a new instance of the <see cref="OnDateRelation"/> class.</summary>
    public OnDateRelation()
        : base("On", "The moment of what is judged falls in the same unit as the evaluation's moment.")
    {
    }

    /// <inheritdoc/>
    public override bool Holds(int comparison) => comparison == 0;
}

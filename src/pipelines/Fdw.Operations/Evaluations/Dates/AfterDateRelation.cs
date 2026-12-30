using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>The moment of what is judged falls after the evaluation's moment.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DateRelations), "After")]
public sealed class AfterDateRelation : DateRelationBase
{
    /// <summary>Initializes a new instance of the <see cref="AfterDateRelation"/> class.</summary>
    public AfterDateRelation()
        : base("After", "The moment of what is judged falls after the evaluation's moment.")
    {
    }

    /// <inheritdoc/>
    public override bool Holds(int comparison) => comparison > 0;
}

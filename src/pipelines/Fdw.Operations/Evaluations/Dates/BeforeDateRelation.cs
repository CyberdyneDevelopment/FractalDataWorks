using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>The moment of what is judged falls before the evaluation's moment.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DateRelations), "Before")]
public sealed class BeforeDateRelation : DateRelationBase
{
    /// <summary>Initializes a new instance of the <see cref="BeforeDateRelation"/> class.</summary>
    public BeforeDateRelation()
        : base("Before", "The moment of what is judged falls before the evaluation's moment.")
    {
    }

    /// <inheritdoc/>
    public override bool Holds(int comparison) => comparison < 0;
}

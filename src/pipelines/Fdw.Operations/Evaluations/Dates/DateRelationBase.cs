using Fdw.Collections;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Base class for the options of <see cref="DateRelations"/> (FDW-9500), using the CRTP pattern.</summary>
public abstract class DateRelationBase : TypeOptionBase<DateRelationBase>, IDateRelation
{
    /// <summary>Initializes a new instance of the <see cref="DateRelationBase"/> class.</summary>
    /// <param name="name">The option name, the value a Date evaluation measures as its relation.</param>
    /// <param name="description">What the relation says, as the console shows it.</param>
    protected DateRelationBase(string name, string description)
        : base(name, name, description, "DateRelations")
    {
    }

    /// <inheritdoc/>
    public abstract bool Holds(int comparison);
}

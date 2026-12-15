namespace Fdw.Data.Abstractions;

/// <summary>
/// An option that says whether a join of its type joins two sources, and whether it matches column pairs (FDW-8068).
/// </summary>
/// <remarks>
/// The facts are data: the save rules and the join code read them from the option, and the type-collection value listing gives them as
/// <c>requiresConditions</c> and <c>joinsSources</c> on <c>/type-collections/JoinTypes/values</c>, so a form offers only what a save accepts
/// without holding the facts itself.
/// </remarks>
public interface IJoinShape
{
    /// <summary>
    /// Gets whether this join type requires join conditions.
    /// </summary>
    /// <remarks>CROSS JOIN does not require conditions.</remarks>
    bool RequiresConditions { get; }

    /// <summary>
    /// Gets whether this join type joins two sources: on a condition, or every row of one with every row of the other.
    /// </summary>
    /// <remarks>True for a join on a condition and for a join that keeps both sides with none (Cross); false for None.</remarks>
    bool JoinsSources { get; }
}

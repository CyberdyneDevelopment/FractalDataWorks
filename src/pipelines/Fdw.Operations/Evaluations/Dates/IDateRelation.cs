using Fdw.Collections;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Where the moment of what is judged falls against a Date evaluation's moment (FDW-9500).</summary>
public interface IDateRelation : ITypeOption<int, IDateRelation>
{
    /// <summary>Whether the relation holds for a comparison of the two moments at the evaluation's granularity.</summary>
    /// <param name="comparison">What <see cref="IDateGranularity.Compare"/> answered: below zero before, zero on, above zero after.</param>
    /// <returns>Whether this relation is the one that holds; exactly one option holds for any comparison.</returns>
    bool Holds(int comparison);
}

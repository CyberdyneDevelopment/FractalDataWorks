namespace Fdw.Data.Abstractions;

/// <summary>
/// An option that says whether a data set key may be of its type (FDW-8042).
/// </summary>
/// <remarks>
/// The fact is data: the data set create and update routes and the data set builder read it from the option, and the type-collection value listing
/// gives it as <c>allowsDataSetKey</c> on <c>/type-collections/KeyTypes/values</c>, so a form offers only what those routes accept without holding
/// the list itself. The provider's save does not read it yet (FDW-8092).
/// </remarks>
public interface IDataSetKeyShape
{
    /// <summary>
    /// Gets whether a data set key may have this type.
    /// </summary>
    /// <remarks>True only for a type some data set reader reads; a type nothing reads would be accepted and then dropped.</remarks>
    bool AllowsDataSetKey { get; }
}

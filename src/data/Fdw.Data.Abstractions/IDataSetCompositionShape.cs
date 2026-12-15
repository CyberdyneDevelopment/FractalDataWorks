namespace Fdw.Data.Abstractions;

/// <summary>
/// An option that says whether a way of combining a data set's sources takes more than one source, and whether it is made of joins (FDW-8068).
/// </summary>
/// <remarks>
/// The facts are data: the save rules read them from the option, and the type-collection value listing gives them as
/// <c>allowsMultipleSources</c> and <c>requiresJoins</c> on <c>/type-collections/DataSetCompositionTypes/values</c>, so a form offers only what
/// a save accepts without holding the facts itself.
/// </remarks>
public interface IDataSetCompositionShape
{
    /// <summary>
    /// Gets whether this composition type permits more than one source.
    /// </summary>
    bool AllowsMultipleSources { get; }

    /// <summary>
    /// Gets whether this composition type requires <see cref="IDataSetJoin"/> entries.
    /// </summary>
    bool RequiresJoins { get; }
}

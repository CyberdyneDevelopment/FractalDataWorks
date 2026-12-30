using System.Collections.Generic;

namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>An attribute documents or record nodes carry (FDW-3398); its data type says which of an <see cref="IAttributeValue"/>'s values is set.</summary>
public interface IAttributeDefinition : IScopedDefinition
{
    /// <summary>Gets the name shown for the attribute.</summary>
    string Name { get; }

    /// <summary>Gets the data type: Text, Number, Date or Flag.</summary>
    string DataType { get; }

    /// <summary>Gets what carries the attribute: Document or Record.</summary>
    string AppliesTo { get; }

    /// <summary>Gets whether a value must be given.</summary>
    bool Required { get; }

    /// <summary>Gets whether documents or nodes can be found by the attribute's value.</summary>
    bool Searchable { get; }

    /// <summary>Gets the values the attribute can be given from a list; empty when any value of its data type is allowed.</summary>
    IReadOnlyList<IAttributeChoice> Choices { get; }

    /// <summary>Gets the data set the attribute's values are picked from, or null when they are not.</summary>
    string? ChoicesFrom { get; }
}

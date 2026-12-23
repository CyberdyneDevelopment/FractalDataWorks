using System.Collections.Generic;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// Then no two rows of the container "&lt;address&gt;" share "&lt;fields&gt;": the fields, read together, hold a value once among the rows the
/// step reads.
/// </summary>
public sealed class DataTestNoRepeatedValuesStep : IDataTestStep
{
    /// <summary>Initializes a new instance of the <see cref="DataTestNoRepeatedValuesStep"/> class.</summary>
    /// <param name="address">The container.</param>
    /// <param name="fields">The fields, read together.</param>
    /// <param name="filter">The filter of the rows read, as written; null reads every row.</param>
    public DataTestNoRepeatedValuesStep(DataTestContainerAddress address, IReadOnlyList<string> fields, string? filter)
    {
        Address = address;
        Fields = fields;
        Filter = filter;
    }

    /// <summary>Gets the container.</summary>
    public DataTestContainerAddress Address { get; }

    /// <summary>Gets the fields, read together.</summary>
    public IReadOnlyList<string> Fields { get; }

    /// <summary>Gets the filter of the rows read, as written; null reads every row.</summary>
    public string? Filter { get; }
}

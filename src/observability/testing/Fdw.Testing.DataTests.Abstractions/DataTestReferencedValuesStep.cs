using System.Collections.Generic;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// Then every "&lt;fields&gt;" of the container "&lt;address&gt;" is held by "&lt;referencedFields&gt;" of the container
/// "&lt;referencedAddress&gt;". A row with an empty value in one of its fields refers to nothing and is not checked.
/// </summary>
public sealed class DataTestReferencedValuesStep : IDataTestStep
{
    /// <summary>Initializes a new instance of the <see cref="DataTestReferencedValuesStep"/> class.</summary>
    /// <param name="address">The container that refers.</param>
    /// <param name="fields">Its fields, read together.</param>
    /// <param name="referencedAddress">The container referred to.</param>
    /// <param name="referencedFields">The fields referred to, in the same order.</param>
    public DataTestReferencedValuesStep(
        DataTestContainerAddress address, IReadOnlyList<string> fields, DataTestContainerAddress referencedAddress, IReadOnlyList<string> referencedFields)
    {
        Address = address;
        Fields = fields;
        ReferencedAddress = referencedAddress;
        ReferencedFields = referencedFields;
    }

    /// <summary>Gets the container that refers.</summary>
    public DataTestContainerAddress Address { get; }

    /// <summary>Gets its fields, read together.</summary>
    public IReadOnlyList<string> Fields { get; }

    /// <summary>Gets the container referred to.</summary>
    public DataTestContainerAddress ReferencedAddress { get; }

    /// <summary>Gets the fields referred to, in the same order.</summary>
    public IReadOnlyList<string> ReferencedFields { get; }
}

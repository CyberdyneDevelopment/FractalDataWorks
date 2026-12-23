namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>Then no row of the container "&lt;address&gt;" is empty in "&lt;column&gt;": every row holds a value in the field.</summary>
public sealed class DataTestNoEmptyFieldStep : IDataTestStep
{
    /// <summary>Initializes a new instance of the <see cref="DataTestNoEmptyFieldStep"/> class.</summary>
    /// <param name="address">The container.</param>
    /// <param name="field">The field.</param>
    public DataTestNoEmptyFieldStep(DataTestContainerAddress address, string field)
    {
        Address = address;
        Field = field;
    }

    /// <summary>Gets the container.</summary>
    public DataTestContainerAddress Address { get; }

    /// <summary>Gets the field.</summary>
    public string Field { get; }
}

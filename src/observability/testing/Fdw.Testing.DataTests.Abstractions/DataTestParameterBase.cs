using Fdw.Collections;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// Base class for the parameter definitions of data test keywords. The parameter's name is <see cref="TypeOptionBase{TKey,T}.Name"/>. Its data type
/// is a member, not a constructor argument: it is another collection's option, read on first use.
/// </summary>
public abstract class DataTestParameterBase : TypeOptionBase<DataTestParameterBase>, IDataTestParameter
{
    /// <summary>Initializes a new instance of the <see cref="DataTestParameterBase"/> class.</summary>
    /// <param name="name">The parameter's name: the placeholder a phrase writes it by.</param>
    /// <param name="required">Whether a step must state it.</param>
    protected DataTestParameterBase(string name, bool required)
        : base(name)
    {
        Required = required;
    }

    /// <inheritdoc />
    public abstract IDataTestParameterDataType DataType { get; }

    /// <inheritdoc />
    public bool Required { get; }
}

using Fdw.Collections;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// A parameter a data test keyword reads from its step (FDW-9686): its name (<see cref="ITypeOption.Name"/>, the placeholder a phrase writes it
/// by, as <c>{dataSet}</c>), its data type, and whether a step must state it. A host reads a keyword's parameters to build a form or an editor's
/// completion.
/// </summary>
/// <remarks>
/// The shipped definitions are options of <see cref="DataTestParameters"/>. A keyword built at run time, as one for a formula whose inputs are its
/// parameters (FDW-9695), implements this interface for each input.
/// </remarks>
public interface IDataTestParameter : ITypeOption<int, IDataTestParameter>
{
    /// <summary>Gets the parameter's data type.</summary>
    IDataTestParameterDataType DataType { get; }

    /// <summary>Gets whether a step must state the parameter; a step that does not is refused, naming it.</summary>
    bool Required { get; }
}

using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// The parameter definitions of the data test keywords (FDW-9686): each a name, a data type and whether a step must state it. A phrase declares the
/// ones it reads. A host adds its own as options of this collection.
/// </summary>
[TypeCollection(typeof(DataTestParameterBase), typeof(IDataTestParameter), typeof(DataTestParameters))]
public abstract partial class DataTestParameters : TypeCollectionBase<DataTestParameterBase, IDataTestParameter>
{
}

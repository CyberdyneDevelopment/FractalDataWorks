using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// The data types of data test parameters (FDW-9686): text, names, numbers, the names of configured things a later step resolves (a data set, a
/// pipeline, a connection, a quality rule), a row count comparison, a filter and a table of rows. A host adds its own as options of this collection.
/// </summary>
[TypeCollection(typeof(DataTestParameterDataTypeBase), typeof(IDataTestParameterDataType), typeof(DataTestParameterDataTypes))]
public abstract partial class DataTestParameterDataTypes : TypeCollectionBase<DataTestParameterDataTypeBase, IDataTestParameterDataType>
{
}

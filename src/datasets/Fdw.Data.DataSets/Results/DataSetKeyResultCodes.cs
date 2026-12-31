using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Results.Abstractions;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// TypeCollection for data set key result codes (Code == "DATASETKEY-{number}").
/// </summary>
[TypeCollection(typeof(DataSetKeyResultCodeBase), typeof(IResultCode), typeof(DataSetKeyResultCodes))]
public abstract partial class DataSetKeyResultCodes : TypeCollectionBase<DataSetKeyResultCodeBase, IResultCode>
{
}

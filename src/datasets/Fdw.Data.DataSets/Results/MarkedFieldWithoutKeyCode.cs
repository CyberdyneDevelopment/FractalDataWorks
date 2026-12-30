using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// A field marked as key has no stored key.
/// </summary>
[TypeOption(typeof(DataSetKeyResultCodes), "MarkedFieldWithoutKey", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class MarkedFieldWithoutKeyCode : DataSetKeyResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MarkedFieldWithoutKeyCode"/> class.
    /// </summary>
    public MarkedFieldWithoutKeyCode()
        : base(20003, "MarkedFieldWithoutKey",
            ResultSeverities.ByName("Error"),
            "DataSet '{name}' save rejected: field '{field}' is marked as key and no key is stated for it; state one in keyFields with its key type",
            isRetryable: false)
    {
    }
}

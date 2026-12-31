using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// A stored key is for a field that is not declared or not marked as key.
/// </summary>
[TypeOption(typeof(DataSetKeyResultCodes), "KeyForUnmarkedField", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class KeyForUnmarkedFieldCode : DataSetKeyResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="KeyForUnmarkedFieldCode"/> class.
    /// </summary>
    public KeyForUnmarkedFieldCode()
        : base(20001, "KeyForUnmarkedField",
            ResultSeverities.ByName("Error"),
            "DataSet '{name}' save rejected: it states a key for '{field}', which is not a declared field marked as key",
            isRetryable: false)
    {
    }
}

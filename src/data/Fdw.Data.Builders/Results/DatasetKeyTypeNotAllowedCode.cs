using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Data.Builders.Results;

/// <summary>
/// A key of the dataset was given no key type, or one a data set key may not have (FDW-8042).
/// </summary>
[TypeOption(typeof(BuilderResultCodes), "DatasetKeyTypeNotAllowed", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DatasetKeyTypeNotAllowedCode : BuilderResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DatasetKeyTypeNotAllowedCode"/> class.
    /// </summary>
    public DatasetKeyTypeNotAllowedCode()
        : base(21036, "DatasetKeyTypeNotAllowed",
            ResultSeverities.ByName("Error"),
            "Dataset '{DatasetName}': key field '{KeyField}' must be given a key type a data set key may have (given: '{KeyType}'); one of: {Allowed}",
            isRetryable: false)
    {
    }
}

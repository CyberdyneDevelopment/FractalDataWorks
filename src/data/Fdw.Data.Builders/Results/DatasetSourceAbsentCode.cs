using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Data.Builders.Results;

/// <summary>
/// A call that adds a source was given none: a null source, a null source list or a null source in a list (FDW-7937).
/// </summary>
[TypeOption(typeof(BuilderResultCodes), "DatasetSourceAbsent", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DatasetSourceAbsentCode : BuilderResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DatasetSourceAbsentCode"/> class.
    /// </summary>
    public DatasetSourceAbsentCode()
        : base(21032, "DatasetSourceAbsent",
            ResultSeverities.ByName("Error"),
            "No source was given to {Call}",
            isRetryable: false)
    {
    }
}

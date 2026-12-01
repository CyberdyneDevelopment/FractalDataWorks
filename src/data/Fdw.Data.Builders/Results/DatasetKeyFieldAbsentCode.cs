using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Data.Builders.Results;

/// <summary>
/// A call that adds a key field was given no name: a blank key field name, a null key field list or a blank name in a list (FDW-7937).
/// </summary>
[TypeOption(typeof(BuilderResultCodes), "DatasetKeyFieldAbsent", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DatasetKeyFieldAbsentCode : BuilderResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DatasetKeyFieldAbsentCode"/> class.
    /// </summary>
    public DatasetKeyFieldAbsentCode()
        : base(21031, "DatasetKeyFieldAbsent",
            ResultSeverities.ByName("Error"),
            "No key field name was given to {Call}",
            isRetryable: false)
    {
    }
}

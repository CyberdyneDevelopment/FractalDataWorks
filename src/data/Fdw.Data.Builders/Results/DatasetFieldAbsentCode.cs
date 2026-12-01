using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Data.Builders.Results;

/// <summary>
/// A call that adds a field was given none: a null field, a null field-building function, a null field list or a null field in a list (FDW-7937).
/// </summary>
[TypeOption(typeof(BuilderResultCodes), "DatasetFieldAbsent", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DatasetFieldAbsentCode : BuilderResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DatasetFieldAbsentCode"/> class.
    /// </summary>
    public DatasetFieldAbsentCode()
        : base(21030, "DatasetFieldAbsent",
            ResultSeverities.ByName("Error"),
            "No field was given to {Call}",
            isRetryable: false)
    {
    }
}

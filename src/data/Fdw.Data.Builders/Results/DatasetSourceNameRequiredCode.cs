using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Data.Builders.Results;

/// <summary>
/// A source was given with a blank source name (FDW-7937).
/// </summary>
[TypeOption(typeof(BuilderResultCodes), "DatasetSourceNameRequired", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DatasetSourceNameRequiredCode : BuilderResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DatasetSourceNameRequiredCode"/> class.
    /// </summary>
    public DatasetSourceNameRequiredCode()
        : base(21033, "DatasetSourceNameRequired",
            ResultSeverities.ByName("Error"),
            "The source given to {Call} has no source name",
            isRetryable: false)
    {
    }
}

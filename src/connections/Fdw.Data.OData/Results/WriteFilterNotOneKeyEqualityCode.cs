using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Data.OData.Results;

/// <summary>
/// The filter of a delete or an update is not one equality on the key.
/// </summary>
[TypeOption(typeof(ODataResultCodes), "WriteFilterNotOneKeyEquality", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WriteFilterNotOneKeyEqualityCode : RestDataResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WriteFilterNotOneKeyEqualityCode"/> class.</summary>
    public WriteFilterNotOneKeyEqualityCode()
        : base(21006, "WriteFilterNotOneKeyEquality",
            ResultSeverities.ByName("Error"),
            "The filter of a write to '{ContainerName}' must be one equality on the key, because an OData write reaches one resource",
            isRetryable: false)
    {
    }
}

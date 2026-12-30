using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Data.OData.Results;

/// <summary>The query reads a second container, through a gathered join or a related rows condition, which an OData request does not.</summary>
[TypeOption(typeof(ODataResultCodes), "UnsupportedRelatedRead", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class UnsupportedRelatedReadCode : RestDataResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="UnsupportedRelatedReadCode"/> class.</summary>
    public UnsupportedRelatedReadCode()
        : base(21005, "UnsupportedRelatedRead",
            ResultSeverities.ByName("Error"),
            "The query on '{ContainerName}' reads container '{RelatedContainer}' too, which an OData request cannot",
            isRetryable: false)
    {
    }
}

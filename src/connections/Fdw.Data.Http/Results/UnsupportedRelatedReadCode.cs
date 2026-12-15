using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Data.Http.Results;

/// <summary>The query reads a second container, through a gathered join or a related rows condition, which an HTTP request does not.</summary>
[TypeOption(typeof(DataHttpResultCodes), "UnsupportedRelatedRead", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class UnsupportedRelatedReadCode : DataHttpResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="UnsupportedRelatedReadCode"/> class.</summary>
    public UnsupportedRelatedReadCode()
        : base(20001, "UnsupportedRelatedRead",
            ResultSeverities.ByName("Error"),
            "The query on '{ContainerName}' reads container '{RelatedContainer}' too, which an HTTP request cannot",
            isRetryable: false)
    {
    }
}

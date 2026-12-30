using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Connections.Http.Abstractions.Results;

/// <summary>The query reads a second container, through a gathered join or a related rows condition, which an HTTP request does not.</summary>
[TypeOption(typeof(HttpResultCodes), "UnsupportedRelatedRead", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class UnsupportedRelatedReadCode : HttpResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="UnsupportedRelatedReadCode"/> class.</summary>
    public UnsupportedRelatedReadCode()
        : base(21014, "UnsupportedRelatedRead",
            ResultSeverities.ByName("Warning"),
            "Protocol '{Protocol}' cannot read container '{Container}' beside the one it queries",
            isRetryable: false)
    {
    }
}

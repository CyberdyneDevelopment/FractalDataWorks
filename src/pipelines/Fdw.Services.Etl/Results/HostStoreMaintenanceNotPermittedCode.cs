using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Etl.Results;

/// <summary>
/// A graph pipeline in a save request maintains a data store the host declares, and the caller does not act in the global tenant (FDW-10466).
/// </summary>
/// <remarks>Category 10 (Forbidden). HTTP 403, carrying the reason, which has the pipeline, the steps and the store.</remarks>
[TypeOption(typeof(EtlResultCodes), "HostStoreMaintenanceNotPermitted", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class HostStoreMaintenanceNotPermittedCode : EtlResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HostStoreMaintenanceNotPermittedCode"/> class.
    /// </summary>
    public HostStoreMaintenanceNotPermittedCode()
        : base(100002, "HostStoreMaintenanceNotPermitted",
            ResultSeverities.ByName("Error"),
            "The graph is refused: {Reason}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}

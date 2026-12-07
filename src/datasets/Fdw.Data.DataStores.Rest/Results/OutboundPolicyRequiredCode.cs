using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Data.DataStores.Rest.Results;

/// <summary>
/// A schema importer was asked to fetch an http address and was built without the outbound address policy.
/// </summary>
/// <remarks>
/// A schema importer reaches an address only through the host's outbound address policy (the platform administrator's list of addresses the host may call).
/// One built without the policy, as the type collection builds its registered option, fetches nothing: it answers this code and opens no connection.
/// </remarks>
[TypeOption(typeof(RestDataStoreResultCodes), "OutboundPolicyRequired", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class OutboundPolicyRequiredCode : RestDataStoreResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundPolicyRequiredCode"/> class.
    /// </summary>
    public OutboundPolicyRequiredCode()
        : base(21003, "OutboundPolicyRequired",
            ResultSeverities.ByName("Error"),
            "The schema importer was built without the outbound address policy, so it does not fetch '{Source}': build it with the policy from the host's container",
            isRetryable: false)
    {
    }
}

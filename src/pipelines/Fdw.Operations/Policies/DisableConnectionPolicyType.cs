using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;

namespace Fdw.Operations.Policies;

/// <summary>The DisableConnection policy type (FDW-9493). Disables the connection until a person enables it again.</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(PolicyTypes), "DisableConnection")]
public sealed class DisableConnectionPolicyType : PolicyTypeOptionBase<DisableConnectionPolicy, DisableConnectionPolicyFactory, DisableConnectionPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DisableConnectionPolicyType"/> class.</summary>
    public DisableConnectionPolicyType()
        : base(
            "DisableConnection",
            "Disable connection",
            "Disables the connection until a person enables it again.",
            actsOn: ["PipelineRun", "ConnectionCheck"],
            actsAt: "OnFire",
            configurationFields: [])
    {
    }
}

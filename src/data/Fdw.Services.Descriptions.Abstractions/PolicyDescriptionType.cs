using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Descriptions.Abstractions;

/// <summary>A policy's description (FDW-9493; the escalation policy's, FDW-7205, before 1.9): what the policy is for and when a rule should refer to it, in the words of whoever made it. Read by whoever holds <c>evaluations:read</c>, the permission the policy routes ask. The policy is the thing described, so the type has no owner: a policy is removed with its own descriptions.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DescriptionTypes), OptionName)]
public sealed class PolicyDescriptionType : DescriptionTypeBase
{
    /// <summary>The type's name, which the policy provider writes and reads its descriptions under.</summary>
    public const string OptionName = "Policy";

    /// <summary>Initializes a new instance of the <see cref="PolicyDescriptionType"/> class.</summary>
    public PolicyDescriptionType()
        : base(OptionName, "evaluations:read", hasOwner: false)
    {
    }
}

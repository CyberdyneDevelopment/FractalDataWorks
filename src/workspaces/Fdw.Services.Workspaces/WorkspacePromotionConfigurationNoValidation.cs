using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Workspaces;

/// <summary>States that <see cref="WorkspacePromotionConfiguration"/> has no validator, and why (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "WorkspacePromotionConfiguration")]
public sealed class WorkspacePromotionConfigurationNoValidation : UnvalidatedConfiguration<WorkspacePromotionConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspacePromotionConfigurationNoValidation"/> class.</summary>
    public WorkspacePromotionConfigurationNoValidation()
        : base("WorkspacePromotionConfiguration", "No validator exists for this configuration yet; recorded by the FDW-3541 audit so that writing it is a stated decision. Replace this with a validator when its rules are stated.")
    {
    }
}

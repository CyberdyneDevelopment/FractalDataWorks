using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;

namespace Fdw.Services.Workspaces.Commands;

/// <summary>ConfigurationCommands TypeOption for the WorkspacePromotion child configuration.</summary>
/// <remarks>Lets the workspace's cascade write and retire the promotion records under it, as for the resources (FDW-8982).</remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "WorkspacePromotion")]
public sealed class WorkspacePromotionConfigurationCommand : ConfigurationCommandBase<WorkspacePromotionConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspacePromotionConfigurationCommand"/> class.</summary>
    public WorkspacePromotionConfigurationCommand() : base("WorkspacePromotion") { }
}

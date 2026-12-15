using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Data;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Maps to <c>workspace.WorkspaceConfiguration</c> for a workspace of the <c>DataDevelopmentWorkspace</c> type: a place a team develops data work before it is promoted (FDW-9443).
/// </summary>
/// <remarks>
/// The type is the <c>Implementation</c> of the workspace's domain row, set by the provider and never persisted here. A workspace is the root of the
/// collaboration hierarchy: members join it, resources belong to it, and the data sets it owns need not be backed by a source yet.
/// </remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Workspace", ServiceType = "DataDevelopmentWorkspace")]
public sealed partial class DataDevelopmentWorkspaceConfiguration
    : WorkspaceConfigurationBase, IWorkspaceImplementationConfiguration
{
    /// <summary>Gets or sets the members of this workspace.</summary>
    [ConfigurationChildCascade(typeof(UpsertOnlyChildCascade))]
    public IList<WorkspaceMemberConfiguration> Members { get; set; } = [];

    /// <summary>Gets or sets the resources attached to this workspace.</summary>
    [ConfigurationChildCascade(typeof(UpsertOnlyChildCascade))]
    public IList<WorkspaceResourceConfiguration> Resources { get; set; } = [];

    /// <summary>Gets or sets the declared relationships between this workspace's data sets.</summary>
    [ConfigurationChildCascade(typeof(UpsertOnlyChildCascade))]
    public IList<WorkspaceRelationshipConfiguration> Relationships { get; set; } = [];

    /// <summary>Gets or sets the requests to join this workspace.</summary>
    [ConfigurationChildCascade(typeof(UpsertOnlyChildCascade))]
    public IList<WorkspaceMembershipRequestConfiguration> MembershipRequests { get; set; } = [];

    /// <summary>Gets or sets the items promoted into this workspace from another (FDW-8982).</summary>
    [ConfigurationChildCascade(typeof(UpsertOnlyChildCascade))]
    public IList<WorkspacePromotionConfiguration> Promotions { get; set; } = [];
}

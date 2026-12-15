using System;
using Fdw.Services.Workspaces;

namespace Fdw.Services.Data.Endpoints;

/// <summary>An answer about a data set, data store or container that tells where it came from when it was promoted into its workspace (FDW-8984).</summary>
public interface IPromotedFromAnswer
{
    /// <summary>Gets the Id of the thing the answer is about, which a promotion keeps.</summary>
    Guid Id { get; }

    /// <summary>Gets or sets where the thing came from when it was promoted into its workspace, or null when it never was.</summary>
    WorkspacePromotedFrom? PromotedFrom { get; set; }
}

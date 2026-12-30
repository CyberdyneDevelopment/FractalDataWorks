using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Workspaces;

/// <summary>A workspace's domain row: the four properties every domain has, and its tenant.</summary>
/// <remarks>A tenant may have a workspace with the name of one in another tenant (FDW-10677).</remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public partial class WorkspaceDomainConfiguration : DomainConfiguration, ITenantOwnedDomainConfiguration
{
    /// <summary>Gets or sets the tenant the workspace belongs to.</summary>
    public Guid TenantId { get; set; }
}

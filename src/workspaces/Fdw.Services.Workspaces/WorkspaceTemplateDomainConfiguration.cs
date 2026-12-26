using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Workspaces;

/// <summary>A workspace template's domain row: the four properties every domain has, and its tenant.</summary>
/// <remarks>A tenant may have a template of its own with the name of a shared one (FDW-10689).</remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public partial class WorkspaceTemplateDomainConfiguration : DomainConfiguration, ITenantOwnedDomainConfiguration
{
    /// <summary>Gets or sets the tenant the template belongs to.</summary>
    public Guid TenantId { get; set; }
}

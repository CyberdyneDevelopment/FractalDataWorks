using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Services.Apps;

/// <summary>A row of the table of the apps organizations took away from what their tenant has (FDW-9997).</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed partial class OrganizationAppRemovalRow
{
    /// <summary>Gets or sets the row's id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the organization's tenant.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets the organization that took the app away.</summary>
    public Guid OrganizationId { get; set; }

    /// <summary>Gets or sets the app's id.</summary>
    public Guid AppId { get; set; }
}

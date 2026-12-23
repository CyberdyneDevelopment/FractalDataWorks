using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Services.Apps;

/// <summary>A row of the table of the apps each tenant has (FDW-9996).</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed partial class TenantAppRow
{
    /// <summary>Gets or sets the row's id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the tenant that has the app.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets the app's id.</summary>
    public Guid AppId { get; set; }
}

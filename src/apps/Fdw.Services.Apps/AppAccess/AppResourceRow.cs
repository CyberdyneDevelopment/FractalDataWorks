using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Services.Apps;

/// <summary>A row of the table of the things each app holds (FDW-10000).</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed partial class AppResourceRow
{
    /// <summary>Gets or sets the row's id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the tenant whose app holds the thing.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets the app's id.</summary>
    public Guid AppId { get; set; }

    /// <summary>Gets or sets what the thing is, as its domain's provider states it.</summary>
    public string ResourceType { get; set; } = string.Empty;

    /// <summary>Gets or sets the thing's durable id.</summary>
    public Guid ResourceId { get; set; }
}

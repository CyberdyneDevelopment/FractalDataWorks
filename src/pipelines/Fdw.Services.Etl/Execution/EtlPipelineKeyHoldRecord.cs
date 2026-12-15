using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// POCO for the <c>etl.PipelineKeyHold</c> table (FDW-8012): a hold that stands on a key of a tenant. Property names MUST match the SQL column names exactly. The table is read through this record and written only
/// by the OpsDb procedures of the hold. OpsDb has no row-level security, so every read filters by <see cref="TenantId"/>.
/// </summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed class EtlPipelineKeyHoldRecord
{
    /// <summary>Gets or sets the tenant the hold is in.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets the claim key that is held: the tenant's id, a colon and the key a pipeline states.</summary>
    public string ClaimKey { get; set; } = string.Empty;

    /// <summary>Gets or sets the durable id of the person who placed the hold.</summary>
    public Guid HeldBy { get; set; }

    /// <summary>Gets or sets when the hold was placed.</summary>
    public DateTimeOffset HeldAt { get; set; }

    /// <summary>Gets or sets why the key is held.</summary>
    public string Reason { get; set; } = string.Empty;
}

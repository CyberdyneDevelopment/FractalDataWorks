using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Services.Etl.Execution;

/// <summary>What the clean-up of run grants reads of a row of <c>pipe.RunGrant</c>: which grant ended, in which tenant and when. It is only read, never written.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed class EndedRunGrantRecord
{
    /// <summary>Gets or sets the grant's id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the tenant the grant was given in.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets when the grant ends.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Gets or sets when the row last changed: for a revoked grant, when it was revoked.</summary>
    public DateTimeOffset ModifyDate { get; set; }

    /// <summary>Gets or sets a value indicating whether this is the current version of the row.</summary>
    public bool IsCurrent { get; set; }

    /// <summary>Gets or sets a value indicating whether the grant was revoked.</summary>
    public bool IsDeleted { get; set; }
}

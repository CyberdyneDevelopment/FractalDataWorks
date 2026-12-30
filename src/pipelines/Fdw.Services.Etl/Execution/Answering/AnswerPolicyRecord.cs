using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Services.Etl.Execution.Answering;

/// <summary>A row of <c>pipe.AnswerPolicy</c> (FDW-6142), as the configuration gateway reads it. It carries its <see cref="TenantId"/>, so a read by name can take the acting tenant's own row before a shared one (FDW-10891).</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed class AnswerPolicyRecord
{
    /// <summary>Gets or sets the policy's id.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Gets or sets the policy's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets how long a request under the policy stays open, in seconds.</summary>
    public int ExpiresAfterSeconds { get; set; }

    /// <summary>Gets or sets the tenant that owns the policy; a shared policy's is the global or default tenant. A read by name prefers the acting tenant's own row (FDW-10891).</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets a value indicating whether this is the current version of the row.</summary>
    public bool IsCurrent { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the row is retired.</summary>
    public bool IsDeleted { get; set; }
}

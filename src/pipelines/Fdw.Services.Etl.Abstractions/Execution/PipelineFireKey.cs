using System;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>The key of one scheduled fire (FDW-4317).</summary>
/// <param name="TenantId">The tenant of the fire.</param>
/// <param name="Text">The schedule Id and the due time.</param>
/// <param name="FireTime">The due time.</param>
public sealed record PipelineFireKey(Guid TenantId, string Text, DateTimeOffset FireTime);

using System;

namespace Fdw.Services.Etl.Execution.Claims;

/// <summary>A key a pipeline states, with the tenant it is stated in (FDW-8012): what a hold is looked up by.</summary>
/// <param name="TenantId">The tenant.</param>
/// <param name="Key">The key, as the pipeline's template expands it.</param>
public sealed record PipelineTenantKey(Guid TenantId, string Key);

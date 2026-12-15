using System;

namespace Fdw.Services.Etl.Execution;

/// <summary>Who a run being started will act as (FDW-8482): its tenant, and the person when it acts as one.</summary>
/// <param name="TenantId">The tenant the run acts in.</param>
/// <param name="PersonId">The person the run acts as; null for a run that acts as its tenant run.</param>
internal sealed record PipelineRunActor(Guid TenantId, Guid? PersonId);

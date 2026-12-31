using System;
using System.Collections.Generic;

namespace Fdw.Services.Pipelines.Abstractions.Rights;

/// <summary>A thing that starts a pipeline with rights somebody gave it.</summary>
/// <param name="Kind">The holder's kind.</param>
/// <param name="Id">The holder's durable id.</param>
/// <param name="TenantId">The holder's tenant.</param>
/// <param name="Name">The holder's name.</param>
/// <param name="PipelineId">The pipeline it starts.</param>
/// <param name="RunGrantId">The grant it carries.</param>
/// <param name="RunRoles">The run roles stored on it.</param>
public sealed record RunRightsHolder(
    string Kind, Guid Id, Guid? TenantId, string Name, Guid PipelineId, Guid? RunGrantId, IReadOnlyList<string> RunRoles);

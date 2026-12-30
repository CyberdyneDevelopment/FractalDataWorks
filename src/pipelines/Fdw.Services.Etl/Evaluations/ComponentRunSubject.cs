using System;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>Which component of which run a <see cref="Fdw.Operations.Abstractions.Policies.ComponentRun"/> is (FDW-9496), apart from what the component did.</summary>
/// <param name="ComponentId">The component's Id in the pipeline's configuration; evaluations are attached to it by it.</param>
/// <param name="Name">The component's name as a subject, "pipeline/component".</param>
/// <param name="TenantId">The tenant the run belongs to.</param>
/// <param name="RunId">The run, or <see langword="null"/> when the component ran outside one.</param>
/// <param name="At">When what it did was measured.</param>
public sealed record ComponentRunSubject(Guid ComponentId, string Name, Guid TenantId, Guid? RunId, DateTimeOffset At);

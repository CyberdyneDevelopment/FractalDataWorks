using System;
using System.Collections.Generic;

namespace Fdw.Services.Pipelines.Abstractions.Runs;

/// <summary>A start that names a stored grant, as <see cref="IGrantedRunPerson"/> judges it: the grant, and the pipeline, tenant and roles of the run.</summary>
/// <param name="GrantId">The stored grant the start names.</param>
/// <param name="PipelineName">The pipeline the run is of, for the refusals to name.</param>
/// <param name="TenantId">The tenant the run belongs to: the person must still be able to act in it.</param>
/// <param name="RunRoles">The roles the run acts with: the grant must allow, and the person must hold, every permission they carry.</param>
public sealed record GrantedRunStart(Guid GrantId, string PipelineName, Guid TenantId, IReadOnlyList<string> RunRoles);

using System;
using System.Collections.Generic;

namespace Fdw.Services.Pipelines.Clients.Abstractions;

/// <summary>
/// One pipeline run in the ETL host's queue: in flight, or waiting for its turn (FDW-3097).
/// </summary>
public class PipelineRunQueueItemResponse
{
    /// <summary>Gets or sets the execution record of the run.</summary>
    public Guid ExecutionId { get; set; }

    /// <summary>Gets or sets the pipeline the run is of.</summary>
    public Guid PipelineId { get; set; }

    /// <summary>Gets or sets the pipeline's name.</summary>
    public required string PipelineName { get; set; }

    /// <summary>Gets or sets the tenant the run belongs to, or <see langword="null"/> for a run that belongs to none.</summary>
    public Guid? TenantId { get; set; }

    /// <summary>Gets or sets when the host accepted the run.</summary>
    public DateTimeOffset QueuedAt { get; set; }

    /// <summary>Gets or sets when the run started, or <see langword="null"/> for a run that has not.</summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>Gets or sets the name of the <c>RunWaitReasons</c> option that says why a waiting run cannot start now, or <see langword="null"/> for a run in flight.</summary>
    public string? WaitReason { get; set; }

    /// <summary>Gets or sets the limit that holds a run back, for a server, tenant or pipeline limit.</summary>
    public int? Limit { get; set; }

    /// <summary>Gets or sets the run that holds this one back, when one does. A caller who does not administer the platform is told of a run of their own tenant only.</summary>
    public Guid? BlockedByExecutionId { get; set; }

    /// <summary>Gets or sets the table both runs write, for a shared table held back by a run the caller is told of.</summary>
    public string? Table { get; set; }

    /// <summary>Gets or sets when a held run joins the queue, for a run its pipeline holds past its limit until a set time (FDW-3129).</summary>
    public DateTimeOffset? HeldUntil { get; set; }

    /// <summary>
    /// Gets or sets the key the run's pipeline states for it, as the pipeline's template expands for the run (FDW-8012): the text a hold on the key is placed and released by. <see langword="null"/> when the
    /// pipeline states none, or its template cannot be expanded for the run.
    /// </summary>
    public string? Key { get; set; }

    /// <summary>
    /// Gets or sets where the run's claim stands, the name of a <c>PipelineRunClaimStates</c> option (FDW-8012): <c>Waiting</c> while the run asks for its claim and does not hold it, which a hold on its key
    /// keeps it at, and <c>Claimed</c> once it holds it, which a hold does not stop. A run that waits for its claim holds its place and is listed as in flight. <see langword="null"/> while the run has not
    /// asked, and while it has handed its claim back.
    /// </summary>
    public string? ClaimState { get; set; }

    /// <summary>
    /// Gets or sets the hold that stands on <see cref="Key"/> in the run's tenant (FDW-8012): who placed it, when and why. <see langword="null"/> when the key is not held, and when the run has no key or belongs
    /// to no tenant. A hold keeps a run whose claim is <c>Waiting</c>, or not yet asked for, from starting its work; it does not stop a run that is already <c>Claimed</c>, which carries the hold all the same.
    /// </summary>
    public PipelineKeyHoldResponse? Hold { get; set; }

    /// <summary>
    /// Gets or sets the components of the run in flight with the stage each runs in and the rows it has passed on so far (FDW-3382), or <see langword="null"/> for a run that
    /// waits for its turn, and for a run the host has not begun to follow.
    /// </summary>
    public IList<PipelineRunComponentResponse>? Components { get; set; }

    /// <summary>
    /// Gets or sets what every link between the components has carried so far (FDW-3778); null for a run that waits and for a run the host
    /// does not follow, as <see cref="Components"/>.
    /// </summary>
    public IList<PipelineRunLinkResponse>? Links { get; set; }

    /// <summary>Gets or sets when the server read the run's figures, or <see langword="null"/> for a run that has none, as <see cref="Components"/> (FDW-5232).</summary>
    public DateTimeOffset? SampledAt { get; set; }

    /// <summary>
    /// Gets or sets the estimated value bytes waiting in the run's links now, each input counted once, or <see langword="null"/> as <see cref="SampledAt"/> (FDW-5232).
    /// </summary>
    public long? QueuedBytes { get; set; }

    /// <summary>Gets or sets the estimated value bytes the run's components hold now, or <see langword="null"/> as <see cref="SampledAt"/> (FDW-5232).</summary>
    public long? HeldBytes { get; set; }

    /// <summary>Gets or sets <see cref="QueuedBytes"/> and <see cref="HeldBytes"/> together: what the run holds now, or <see langword="null"/> as <see cref="SampledAt"/> (FDW-5232).</summary>
    public long? TotalBytes { get; set; }

    /// <summary>
    /// Gets or sets what the byte figures measure: <c>EstimatedValueBytes</c>, an estimate of the memory the row values hold from their types, not process memory; or
    /// <see langword="null"/> as <see cref="SampledAt"/> (FDW-5232).
    /// </summary>
    public string? BytesMeasure { get; set; }
}

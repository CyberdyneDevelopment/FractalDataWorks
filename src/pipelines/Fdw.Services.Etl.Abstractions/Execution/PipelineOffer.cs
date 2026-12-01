using System;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>One offer of a pipeline (FDW-6135): to the whole tenant (no person and no role), to one person, or to the holders of one role.</summary>
public sealed class PipelineOffer
{
    /// <summary>Gets or sets the offer's id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the pipeline offered.</summary>
    public Guid PipelineId { get; set; }

    /// <summary>Gets or sets the person it is offered to; empty with the role empty means the whole tenant.</summary>
    public Guid? PersonId { get; set; }

    /// <summary>Gets or sets the role whose holders it is offered to.</summary>
    public string? RoleName { get; set; }

    /// <summary>
    /// Gets or sets the account name of the person it is offered to (FDW-8022), on the list of offers: <see langword="null"/> unless <see cref="PersonNameState"/> is <c>Shown</c>.
    /// </summary>
    public string? PersonName { get; set; }

    /// <summary>
    /// Gets or sets what the list of offers says about the person's name (FDW-8022), the name of a <c>PersonNameStates</c> option; <see langword="null"/> for an offer to a role or to the whole tenant.
    /// </summary>
    public string? PersonNameState { get; set; }
}

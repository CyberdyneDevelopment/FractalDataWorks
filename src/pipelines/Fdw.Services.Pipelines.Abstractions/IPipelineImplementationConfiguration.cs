using System;
using System.Collections.Generic;
using Fdw.Configuration;

namespace Fdw.Services.Pipelines.Abstractions;

/// <summary>
/// The contract every Pipeline implementation carries.
/// </summary>
/// <remarks>
/// The marker is what keeps the domain closed: only a configuration carrying it can be registered
/// against this domain or handed back by a read of it. A <c>pipe.Pipeline</c> domain row names the
/// implementation it is, and that implementation's own row lives in its own table --
/// <c>pipe.EtlPipeline</c> for "Etl" -- linked by a <c>PipelineId</c>/<c>PipelineRowId</c> foreign
/// key. A read through the domain is already dispatched, so a caller is handed the implementation
/// rather than something to unwrap.
/// </remarks>
public interface IPipelineImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets or sets the organization the pipeline belongs to; null when it belongs to the tenant as a whole.</summary>
    /// <remarks>
    /// Kept on the pipeline's domain row (<c>pipe.Pipeline</c>, FDW-9999), for every pipeline type, and stamped on the implementation a read hands back. The run events are sent to
    /// the group of this organization (<c>org:{id}:pipeline-updates</c>), which the hub joins from the caller's <c>orgId</c> claim. It is decided when the pipeline is made; no
    /// route changes it.
    /// </remarks>
    Guid? OrganizationId { get; set; }

    /// <summary>Gets or sets what the pipeline is for, or <see langword="null"/> when nobody wrote one.</summary>
    /// <remarks>
    /// Kept in the descriptions table, not in a column of either pipeline table (FDW-7323): saving the pipeline writes it in the unit of the save, and reading
    /// the pipeline fills it unless the read states <c>WithoutFilledMembers</c>, which leaves it empty (not read). A pipeline saved with no text removes the one it had.
    /// </remarks>
    string? Description { get; set; }

    /// <summary>Gets the parameters of the pipeline that carry a description, none for an implementation that declares none (FDW-7323).</summary>
    /// <remarks>The provider keeps their descriptions in the descriptions table, owned by this pipeline, beside the pipeline's own.</remarks>
    IReadOnlyList<IDescribedPipelineParameter> DescribedParameters { get; }

    /// <summary>Gets when the engine's row for this version of the pipeline was written (FDW-1149).</summary>
    /// <remarks>
    /// A column of the engine's own row, read like the pipeline's other settings. A save writes a new version of the row, so
    /// this is the time of the last save and a caller can tell a pipeline it opened has since been saved again.
    /// </remarks>
    DateTimeOffset CreateDate { get; }

    /// <summary>Gets when the engine's row for this version of the pipeline was last modified (FDW-1149).</summary>
    DateTimeOffset ModifyDate { get; }
}

using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Pipelines;

/// <summary>The pipelines domain's record: the four properties every domain has, and the organization a pipeline belongs to (FDW-9999).</summary>
/// <remarks>
/// Maps to <c>pipe.Pipeline</c> in ConfigurationDb, whose <c>OrganizationId</c> column is the only place a pipeline's organization is kept: no pipeline type's own table holds it.
/// The organization is decided when the pipeline is made and no route changes it (<see cref="PipelineOwner"/>), so this row is never written a second time for it.
/// </remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public partial class PipelineDomainConfiguration : DomainConfiguration, IOrganizationOwnedDomainConfiguration
{
    /// <summary>Gets or sets the organization the pipeline belongs to; null when it belongs to the tenant as a whole.</summary>
    public Guid? OrganizationId { get; set; }
}

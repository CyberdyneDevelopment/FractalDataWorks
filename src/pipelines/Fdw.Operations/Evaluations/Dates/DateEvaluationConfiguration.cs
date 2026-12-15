using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Operations.Configuration;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>
/// The configuration of a Date evaluation (FDW-9500), workflow.DateEvaluationConfiguration: what every evaluation states, and the moment, the time zone it is read in and the
/// granularity (a <see cref="DateGranularities"/> option) the moment of what is judged is compared at. Each is required; none is assumed.
/// </summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class DateEvaluationConfiguration : IEvaluationImplementationConfiguration
{
    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Domain { get; set; } = string.Empty;

    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted. It is the name of the evaluation type.</remarks>
    public string Implementation { get; set; } = string.Empty;

    /// <summary>Gets or sets the unique identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name, unique in a tenant.</summary>
    public string Name { get; set; } = string.Empty;

    /// <inheritdoc/>
    // Why [NotStored]: the description is kept in the descriptions table in the language of the caller's tenant, which the implementation table cannot hold; the provider
    // fills the member for every set it reads. Off the mapper, it is no column of the table.
    [NotStored]
    public string? Description { get; set; }

    /// <inheritdoc/>
    public bool IsEnabled { get; set; }

    /// <inheritdoc/>
    public bool FiresOnEntry { get; set; }

    /// <inheritdoc/>
    [ConfigurationChildCascade(typeof(AuthoritativeChildCascade))]
    public IList<EvaluationRuleConfiguration> Rules { get; set; } = [];

    /// <summary>Gets or sets the moment the moment of what is judged is compared with.</summary>
    public DateTimeOffset Moment { get; set; }

    /// <summary>Gets or sets the time zone both moments are read in, an id <see cref="TimeZoneInfo"/> knows on the server.</summary>
    public string TimeZone { get; set; } = string.Empty;

    /// <summary>Gets or sets the unit the two are compared at, the name of a <see cref="DateGranularities"/> option.</summary>
    public string Granularity { get; set; } = string.Empty;
}

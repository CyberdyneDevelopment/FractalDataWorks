using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Operations.Configuration;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>
/// The configuration of a DateWindow evaluation (FDW-9500), workflow.DateWindowEvaluationConfiguration: what every evaluation states, the window's kind (a
/// <see cref="DateWindowKinds"/> option), what that kind states, and the time zone. A Fixed window states StartsAt and EndsAt; a Recurring one states its days, one row each
/// in workflow.DateWindowEvaluationDay, and FromTime and ToTime.
/// </summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class DateWindowEvaluationConfiguration : IEvaluationImplementationConfiguration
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

    /// <summary>Gets or sets the window's kind, the name of a <see cref="DateWindowKinds"/> option.</summary>
    public string WindowKind { get; set; } = string.Empty;

    /// <summary>Gets or sets when a Fixed window opens; a Recurring window states none.</summary>
    public DateTimeOffset? StartsAt { get; set; }

    /// <summary>Gets or sets when a Fixed window closes; a Recurring window states none.</summary>
    public DateTimeOffset? EndsAt { get; set; }

    /// <summary>Gets or sets the wall time a Recurring window opens on each of its days; a Fixed window states none.</summary>
    public TimeOnly? FromTime { get; set; }

    /// <summary>Gets or sets the wall time a Recurring window closes; earlier than FromTime, it closes on the next day. A Fixed window states none.</summary>
    public TimeOnly? ToTime { get; set; }

    /// <summary>Gets or sets the time zone the window is read in, an id <see cref="TimeZoneInfo"/> knows on the server.</summary>
    public string TimeZone { get; set; } = string.Empty;

    /// <summary>Gets or sets the days a Recurring window is open on; a Fixed window states none.</summary>
    public IList<DateWindowEvaluationDayConfiguration> Days { get; set; } = [];
}

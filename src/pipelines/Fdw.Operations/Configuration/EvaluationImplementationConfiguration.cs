using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Operations.Configuration;

/// <summary>
/// An evaluation (FDW-3936): an ordered list of rules over the values one kind of subject reports. The Implementation of its domain row names the evaluation type (an option
/// of EvaluationTypes), which says what subject it judges and which values a rule may name. It is attached to subjects through the link table of each subject kind.
/// </summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class EvaluationImplementationConfiguration : IEvaluationImplementationConfiguration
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
    // Why [NotStored]: the description is kept in the descriptions table in the language of the caller's tenant (FDW-7205), which the implementation table cannot hold, so the
    // column is gone; the provider fills the member for every set it reads. Off the mapper, it is no column of the table.
    [NotStored]
    public string? Description { get; set; }

    /// <inheritdoc/>
    public bool IsEnabled { get; set; }

    /// <inheritdoc/>
    public bool FiresOnEntry { get; set; }

    /// <inheritdoc/>
    public string SubjectKind { get; set; } = string.Empty;

    /// <inheritdoc/>
    public IList<EvaluationParameterConfiguration> Parameters { get; set; } = [];

    /// <inheritdoc/>
    public IList<EvaluationRuleConfiguration> Rules { get; set; } = [];
}

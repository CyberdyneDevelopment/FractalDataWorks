using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Operations.Abstractions.Policies;

namespace Fdw.Operations.Policies;

/// <summary>The configuration of a HoldNewRuns policy (FDW-9493), workflow.HoldNewRunsPolicyConfiguration. Refuses new runs: while the rule's criteria hold, for the minutes the policy states, or until a person releases the hold.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class HoldNewRunsPolicyConfiguration : IPolicyImplementationConfiguration
{
    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Domain { get; set; } = string.Empty;

    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted. It is the name of the policy type.</remarks>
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

    /// <summary>Gets or sets how long new runs are held, a <see cref="HoldKinds"/> option.</summary>
    public string HoldKind { get; set; } = string.Empty;

    /// <summary>Gets or sets the minutes new runs are held, for <c>ForDuration</c> only.</summary>
    public int? HoldMinutes { get; set; }
}

using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Operations.Abstractions.Policies;

namespace Fdw.Operations.Policies;

/// <summary>The configuration of a PauseSchedule policy (FDW-9493), workflow.PauseSchedulePolicyConfiguration. Pauses the schedule: until a person enables it again, or for the minutes the policy states; a run it already started finishes.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class PauseSchedulePolicyConfiguration : IPolicyImplementationConfiguration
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

    /// <summary>Gets or sets how long the schedule is paused, a <see cref="PauseKinds"/> option.</summary>
    public string PauseKind { get; set; } = string.Empty;

    /// <summary>Gets or sets the minutes the schedule is paused, for <c>ForDuration</c> only.</summary>
    public int? PauseMinutes { get; set; }
}

using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Operations.Abstractions.Policies;

namespace Fdw.Operations.Policies;

/// <summary>The configuration of a StopRun policy (FDW-9493), workflow.StopRunPolicyConfiguration. Stops the run the values were measured in; its records end Cancelled and the run message carries the reason.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class StopRunPolicyConfiguration : IPolicyImplementationConfiguration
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
}

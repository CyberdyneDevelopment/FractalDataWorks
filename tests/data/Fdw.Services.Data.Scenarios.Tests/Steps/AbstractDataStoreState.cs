namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The abstract data store one scenario makes (FDW-8723), and what it read of it before it changed it.</summary>
internal sealed class AbstractDataStoreState
{
    /// <summary>Gets or sets the store's name, once the scenario has asked for it to be made.</summary>
    internal string? Name { get; set; }

    /// <summary>Gets or sets the store's id as it was made.</summary>
    internal string? Id { get; set; }

    /// <summary>Gets the store's name, which a step after its creation needs.</summary>
    internal string Made => Name ?? throw new System.InvalidOperationException("The scenario uses the abstract data store before it made one.");
}

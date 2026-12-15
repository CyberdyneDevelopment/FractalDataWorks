using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Tests.Steps;

/// <summary>What one scenario of FederationOptions.feature holds between its steps: the store, the data set it saves and the answers of its save and read.</summary>
internal sealed class FederationOptionScenario
{
    /// <summary>Gets the store the scenario saves into and reads from.</summary>
    public FederationOptionStore Store { get; } = new();

    /// <summary>Gets or sets the data set the scenario saves; null until a Given step states it.</summary>
    public IDataSetImplementationConfiguration? DataSet { get; set; }

    /// <summary>Gets or sets what the last save answered; null until a save.</summary>
    public IGenericResult? Saved { get; set; }

    /// <summary>Gets or sets what the last read answered; null until a read.</summary>
    public IGenericResult<IDataSetImplementationConfiguration>? Read { get; set; }
}

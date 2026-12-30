namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>What a file join scenario made on the host and the setting it changed, so its after-scenario hook removes and puts back exactly that.</summary>
internal sealed class FileJoinState
{
    internal string? DataStore { get; set; }

    // The second data store of a scenario whose data set reads across two stores (FDW-8481).
    internal string? SecondDataStore { get; set; }

    internal string? DataSet { get; set; }

    // Whether the scenario changed the setting, and what the server stated before it did; null when it stated none.
    internal bool SettingChanged { get; set; }

    internal string? SettingBefore { get; set; }
}

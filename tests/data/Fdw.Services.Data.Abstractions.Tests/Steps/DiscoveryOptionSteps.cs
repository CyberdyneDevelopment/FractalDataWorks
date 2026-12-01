using Reqnroll;

namespace Fdw.Services.Data.Abstractions.Tests.Steps;

/// <summary>The steps of DataStoreDiscoveryOptions.feature.</summary>
[Binding]
internal sealed class DiscoveryOptionSteps
{
    private readonly AbstractionsScenario _scenario;

    public DiscoveryOptionSteps(AbstractionsScenario scenario) => _scenario = scenario;

    [When("discovery options are stated that exclude the schemas {string}, discover views, indexes, foreign keys and descriptions, and give no include list")]
    public void DiscoveryOptionsAreStatedWithNoIncludeList(string excludedSchemas) =>
        _scenario.Options = new DataStoreDiscoveryOptions() { ExcludedSchemas = excludedSchemas.Split(", "), DiscoverViews = true, DiscoverIndexes = true, DiscoverForeignKeys = true, DiscoverDescriptions = true };

    [Then("the options hold no include list")]
    public void TheOptionsHoldNoIncludeList() => _scenario.Options.ShouldNotBeNull().IncludeOnlySchemas.ShouldBeNull();
}

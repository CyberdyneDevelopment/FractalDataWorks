using Reqnroll;

namespace Fdw.Data.Importers.Abstractions.Tests.Steps;

/// <summary>The steps of SchemaImporterSources.feature: an importer checks the source it is given, and states its configuration key.</summary>
[Binding]
internal sealed class SchemaImporterSteps
{
    private readonly ImporterScenario _scenario;

    public SchemaImporterSteps(ImporterScenario scenario) => _scenario = scenario;

    [Given("a schema importer called {string}")]
    public void GivenASchemaImporterCalled(string name) => _scenario.Importer = new TestSchemaImporter(name);

    [Given("a source with no value")]
    public void GivenASourceWithNoValue() => _scenario.Source = null;

    [Given("a source with an empty value")]
    public void GivenASourceWithAnEmptyValue() => _scenario.Source = string.Empty;

    [Given("a source with a blank value")]
    public void GivenASourceWithABlankValue() => _scenario.Source = "   ";

    [Given("a source with the content {string}")]
    public void GivenASourceWithTheContent(string content) => _scenario.Source = content;

    [When("the source is checked")]
    public async Task TheSourceIsChecked()
        => _scenario.Checked = await _scenario.Importer.ShouldNotBeNull().Validate(_scenario.Source!, TestContext.Current.CancellationToken);

    [Then("the source is refused")]
    public void TheSourceIsRefused() => _scenario.Checked.ShouldNotBeNull().IsSuccess.ShouldBeFalse();

    [Then("the source is accepted and reported valid")]
    public void TheSourceIsAcceptedAndReportedValid()
    {
        var result = _scenario.Checked.ShouldNotBeNull();

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBeTrue();
    }

    [Then("its configuration key is {string}")]
    public void ItsConfigurationKeyIs(string key) => _scenario.Importer.ShouldNotBeNull().ConfigurationKey.ShouldBe(key);
}

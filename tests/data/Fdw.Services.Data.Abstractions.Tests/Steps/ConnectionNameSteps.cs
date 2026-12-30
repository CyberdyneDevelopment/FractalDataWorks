using Reqnroll;

namespace Fdw.Services.Data.Abstractions.Tests.Steps;

/// <summary>The steps of ConnectionNameGuards.feature: each runs the scan the old test ran, and asserts that it found nothing.</summary>
[Binding]
internal sealed class ConnectionNameSteps
{
    private readonly AbstractionsScenario _scenario;

    public ConnectionNameSteps(AbstractionsScenario scenario) => _scenario = scenario;

    [When("the source files are scanned for connection name literals")]
    public void TheSourceFilesAreScannedForLiterals() => _scenario.Offenders = ConnectionNameScan.FilesWithCodeLiteral().ToList();

    [When("the source files are scanned for default data store names")]
    public void TheSourceFilesAreScannedForDefaultDataStoreNames() => _scenario.Offenders = ConnectionNameScan.DefaultDataStoreNamesNotReadFromAHolder();

    [When("the source files are scanned for writable connection names")]
    public void TheSourceFilesAreScannedForWritableNames() => _scenario.Offenders = ConnectionNameScan.FilesWithAWritableName();

    [When("the source files are scanned for the gateway of the host's own services")]
    public void TheSourceFilesAreScannedForTheHostServicesGateway() => _scenario.Offenders = GatewayNameScan.FilesThatAskForTheHostServicesGateway();

    [When("the source files are scanned for the main data gateway")]
    public void TheSourceFilesAreScannedForTheMainGateway() => _scenario.Offenders = GatewayNameScan.FilesThatAskForTheMainGateway();

    [When("the source files are scanned for data gateway names")]
    public void TheSourceFilesAreScannedForGatewayNames() => _scenario.Offenders = GatewayNameScan.GatewayNamesThatAreNotConstants();

    [Then("only the listed services ask for it")]
    public void OnlyTheListedServicesAskForIt() => _scenario.Offenders.ShouldNotBeNull().ShouldBeEmpty(GatewayNameScan.UserReason);

    [Then("only the classes that read a person's own data ask for it")]
    public void OnlyTheClassesOfAPersonsDataAskForIt() => _scenario.Offenders.ShouldNotBeNull().ShouldBeEmpty(GatewayNameScan.MainReason);

    [Then("every data gateway is asked for by a constant")]
    public void EveryDataGatewayIsAskedForByAConstant() => _scenario.Offenders.ShouldNotBeNull().ShouldBeEmpty(GatewayNameScan.NameReason);

    [Then("no source file writes a connection name literal in code")]
    public void NoSourceFileWritesALiteral() => _scenario.Offenders.ShouldNotBeNull().ShouldBeEmpty(ConnectionNameScan.LiteralReason);

    [Then("every default data store name is read from its holder when asked, never captured at construction")]
    public void EveryDefaultDataStoreNameIsReadWhenAsked() => _scenario.Offenders.ShouldNotBeNull().ShouldBeEmpty(ConnectionNameScan.DefaultDataStoreNameReason);

    [Then("no connection name holder or domain collection has a writable name")]
    public void NoHolderHasAWritableName() => _scenario.Offenders.ShouldNotBeNull().ShouldBeEmpty(ConnectionNameScan.WritableNameReason);
}

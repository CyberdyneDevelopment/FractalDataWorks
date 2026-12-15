using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Data;
using Fdw.Messages;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Settings.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Settings.Tests.Steps;

/// <summary>The steps of UnrecordedContainersSetting.feature: what the policy answers over what the platform and tenant settings hold (FDW-7988).</summary>
[Binding]
internal sealed class UnrecordedContainersSettingSteps
{
    private const string Name = SettingDefinitions.UnrecordedContainersInRuns;

    private readonly UnrecordedContainersSettingScenario _scenario;

    public UnrecordedContainersSettingSteps(UnrecordedContainersSettingScenario scenario) => _scenario = scenario;

    [Given("the platform states nothing about unrecorded containers")]
    public void GivenThePlatformStatesNothing() => _scenario.Platform = null;

    [Given("the platform states {string} about unrecorded containers")]
    public void GivenThePlatformStates(string value) => _scenario.Platform = Platform(value, active: true, locked: false);

    [Given("the platform states {string} about unrecorded containers and locks it")]
    public void GivenThePlatformStatesAndLocks(string value) => _scenario.Platform = Platform(value, active: true, locked: true);

    [Given("the platform's row states {string} about unrecorded containers and is inactive")]
    public void GivenThePlatformRowIsInactive(string value) => _scenario.Platform = Platform(value, active: false, locked: false);

    [Given("tenant {string} states {string} about unrecorded containers")]
    public void GivenTheTenantStates(string tenant, string value) => _scenario.Tenants.ShouldNotBeNull().Add(new TenantSettingImplementationConfiguration
    {
        TenantId = _scenario.Tenant(tenant),
        SettingName = Name,
        SettingValue = value,
        IsActive = true,
    });

    [Given("the platform's settings cannot be read")]
    public void GivenThePlatformCannotBeRead() => _scenario.PlatformUnreadable = true;

    [Given("the platform holds the record of the setting without its value row")]
    public void GivenTheRecordHasNoRow() => _scenario.RecordWithoutRow = true;

    [Given("the tenants' settings cannot be read")]
    public void GivenTheTenantsCannotBeRead() => _scenario.Tenants = null;

    [Given("the host declares {string} for unrecorded containers at registration")]
    public void GivenTheHostDeclares(string value)
    {
        _scenario.HostDeclared = true;
        ServiceTypeDefaults.Override(UnrecordedContainerOption.Instance, UnrecordedContainerOption.UnrecordedContainersInRuns, value);
    }

    [When("a run of tenant {string} asks whether it may use a table that is not recorded")]
    public async Task WhenARunAsks(string tenant) =>
        _scenario.Answer = await new UnrecordedContainerPolicy(Server().Object, Tenants().Object, NullLogger<UnrecordedContainerPolicy>.Instance)
            .Allows(_scenario.Tenant(tenant), TestContext.Current.CancellationToken);

    [Then("the run may use it")]
    public void ThenTheRunMayUseIt() => Answered().ShouldBeTrue();

    [Then("the run may not use it")]
    public void ThenTheRunMayNotUseIt() => Answered().ShouldBeFalse();

    [Then("the run is refused with {string}")]
    public void ThenTheRunIsRefused(string code)
    {
        var answer = _scenario.Answer.ShouldNotBeNull();
        answer.IsFailure.ShouldBeTrue();
        answer.Messages.Select(message => message.Code).ShouldContain(code);
    }

    // The declared value is held for the process; a scenario that changed it states the framework's own value again.
    [AfterScenario]
    public void PutTheDeclaredValueBack()
    {
        if (_scenario.HostDeclared)
        {
            ServiceTypeDefaults.Override(UnrecordedContainerOption.Instance, UnrecordedContainerOption.UnrecordedContainersInRuns, UnrecordedContainerOption.Allowed);
        }
    }

    private static ServerSettingImplementationConfiguration Platform(string value, bool active, bool locked) => new()
    {
        Name = Name,
        DataType = "String",
        SettingValue = value,
        IsActive = active,
        IsLocked = locked,
    };

    // The platform's settings as the policy reads them: the domain record of the setting, then its value row.
    private Mock<IServerSettingConfigurationProvider> Server()
    {
        var server = new Mock<IServerSettingConfigurationProvider>(MockBehavior.Strict);
        if (_scenario.PlatformUnreadable)
        {
            server.Setup(s => s.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(GenericResult<ConfigurationPage<DomainConfiguration>>.Failure(new GenericMessage("the platform settings did not answer")));
            return server;
        }

        var held = _scenario.Platform is not null || _scenario.RecordWithoutRow;
        server.Setup(s => s.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(held ? ServerSettingStore.Records(new DomainConfiguration { Name = Name }) : ServerSettingStore.Records());
        server.Setup(s => s.Get(Name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IServerSettingImplementationConfiguration>.Success(_scenario.Platform!));
        return server;
    }

    private Mock<ITenantSettingConfigurationProvider> Tenants()
    {
        var tenants = new Mock<ITenantSettingConfigurationProvider>();
        tenants.Setup(t => t.Get(It.IsAny<CancellationToken>())).ReturnsAsync(_scenario.Tenants is { } rows
            ? GenericResult<IReadOnlyList<ITenantSettingImplementationConfiguration>>.Success(rows)
            : GenericResult<IReadOnlyList<ITenantSettingImplementationConfiguration>>.Failure(new GenericMessage("the tenant settings did not answer")));
        return tenants;
    }

    private bool Answered()
    {
        var answer = _scenario.Answer.ShouldNotBeNull();
        answer.IsSuccess.ShouldBeTrue(answer.CurrentMessage);
        return answer.Value;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Services.Tenants.Configuration;

namespace Fdw.Services.Multitenancy.Endpoints.Tests;

/// <summary>
/// Tests for the feature switches over tenants and organizations (FDW-1580): a feature is on for a tenant when the platform switched it
/// on, on for an organization when its tenant did too, and off at a higher level means off below.
/// </summary>
public sealed class FeatureEnablementTests
{
    private static readonly Guid Tenant = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Finance = new("44444444-0000-0000-0000-000000000001");
    private static readonly FeatureTables Tables = new("PlatformConfiguration", "tenant", "TenantFeatures", "OrganizationFeatures");

    private static (FeatureEnablement Service, Mock<IConfigurationGateway> Gateway) Create(
        string[] tenantFeatures, string[] organizationFeatures, bool gatewayFails = false)
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<TenantFeatureRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<TenantFeatureRow>>.Succeeded([.. tenantFeatures.Select(feature => new TenantFeatureRow { Id = Guid.NewGuid(), TenantId = Tenant, Feature = feature })]));
        gateway.Setup(g => g.Execute<IEnumerable<OrganizationFeatureRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<OrganizationFeatureRow>>.Succeeded([.. organizationFeatures.Select(feature => new OrganizationFeatureRow { Id = Guid.NewGuid(), TenantId = Tenant, OrganizationId = Finance, Feature = feature })]));
        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.Succeeded(1));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get("PlatformConfiguration")).Returns(gatewayFails
            ? Failure.From(new GenericMessage("the configuration gateway is down"))
            : Result<IConfigurationGateway>.Succeeded(gateway.Object));
        return (new FeatureEnablement(gateways.Object, Tables, RetentionTestScope.Scope(true).Object, RetentionTestScope.Authority(true).Object, NullLogger<FeatureEnablement>.Instance), gateway);
    }

    // The equal conditions of a query, by property, from every group of its filter.
    private static List<(string Property, object? Value)> Conditions(IDataCommand command)
    {
        var found = new List<(string Property, object? Value)>();
        var pending = new Stack<IFilterNode>();
        if (command is IQueryCommand { Filter.Root: { } root })
        {
            pending.Push(root);
        }

        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node is FilterCondition { Operator: EqualOperator } condition)
            {
                found.Add((condition.PropertyName, condition.Value));
            }
            else if (node is FilterGroup group)
            {
                foreach (var child in group.Nodes)
                {
                    pending.Push(child);
                }
            }
        }

        return found;
    }

    private static void Writes(Mock<IConfigurationGateway> gateway, Times times)
        => gateway.Verify(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), times);

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATenantHasWhatThePlatformSwitchedOnAndTheRestIsOffAtThePlatform()
    {
        var (service, _) = Create(["Documents"], []);

        var states = await service.ForTenant(Tenant, TestContext.Current.CancellationToken);

        states.HasSucceeded(out var statesValue).ShouldBeTrue();
        var documents = statesValue!.Single(state => state.Name == "Documents");
        documents.Enabled.ShouldBeTrue();
        documents.OffAt.ShouldBeNull();
        var studio = statesValue!.Single(state => state.Name == "InsightStudio");
        studio.Enabled.ShouldBeFalse();
        studio.OffAt.ShouldBe(FeatureState.PlatformLevel);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFeatureOffForTheTenantIsOffForItsOrganizationsAtThePlatformEvenWithAnOrganizationRow()
    {
        var (service, _) = Create([], ["Documents"]);

        var states = await service.ForOrganization(Finance, TestContext.Current.CancellationToken);

        var documents = states.ShouldHaveSucceeded()!.Single(state => state.Name == "Documents");
        documents.Enabled.ShouldBeFalse();
        documents.OffAt.ShouldBe(FeatureState.PlatformLevel);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFeatureTheTenantHasButDidNotSwitchOnForTheOrganizationIsOffAtTheTenant()
    {
        var (service, _) = Create(["Documents"], []);

        var states = await service.ForOrganization(Finance, TestContext.Current.CancellationToken);

        var documents = states.ShouldHaveSucceeded()!.Single(state => state.Name == "Documents");
        documents.Enabled.ShouldBeFalse();
        documents.OffAt.ShouldBe(FeatureState.TenantLevel);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFeatureSwitchedOnAtBothLevelsIsOnForTheOrganization()
    {
        var (service, _) = Create(["Documents"], ["Documents"]);

        var states = await service.ForOrganization(Finance, TestContext.Current.CancellationToken);

        states.ShouldHaveSucceeded()!.Single(state => state.Name == "Documents").Enabled.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATenantCannotSwitchOnForAnOrganizationWhatThePlatformHasNotSwitchedOnForTheTenant()
    {
        var (service, gateway) = Create([], []);

        var set = await service.SetForOrganization(Finance, "Documents", true, TestContext.Current.CancellationToken);

        set.IsFailure.ShouldBeTrue();
        Writes(gateway, Times.Never());
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATenantSwitchesOnForAnOrganizationWhatThePlatformSwitchedOnForTheTenant()
    {
        var (service, gateway) = Create(["Documents"], []);

        var set = await service.SetForOrganization(Finance, "Documents", true, TestContext.Current.CancellationToken);

        set.HasSucceeded(out _).ShouldBeTrue();
        Writes(gateway, Times.Once());
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ASwitchThatCannotBeWrittenKeepsTheStoresCodeFirst()
    {
        var (service, gateway) = Create(["Documents"], []);
        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "the store is down", "TEST-81010", "Test")));

        var set = await service.SetForOrganization(Finance, "Documents", true, TestContext.Current.CancellationToken);

        set.IsFailure.ShouldBeTrue();
        set.Messages[0].Code.ShouldBe("TEST-81010");
        set.CurrentMessage.ShouldNotBeNull().ShouldContain("could not be written");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task SwitchingOffForAnOrganizationRemovesItsRowEvenWhenTheTenantLostTheFeature()
    {
        var (service, gateway) = Create([], ["Documents"]);

        var set = await service.SetForOrganization(Finance, "Documents", false, TestContext.Current.CancellationToken);

        set.HasSucceeded(out _).ShouldBeTrue();
        Writes(gateway, Times.Once());
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task SwitchingToTheStateAFeatureIsAlreadyInWritesNothing()
    {
        var (service, gateway) = Create(["Documents"], []);

        var on = await service.SetForTenant(Tenant, "Documents", true, TestContext.Current.CancellationToken);
        var off = await service.SetForTenant(Tenant, "InsightStudio", false, TestContext.Current.CancellationToken);

        on.HasSucceeded(out _).ShouldBeTrue();
        off.HasSucceeded(out _).ShouldBeTrue();
        Writes(gateway, Times.Never());
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThePlatformSwitchesAFeatureOnAndOffForATenantWithOneWriteEach()
    {
        var (on, onGateway) = Create([], []);
        var (off, offGateway) = Create(["Documents"], []);

        (await on.SetForTenant(Tenant, "Documents", true, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        (await off.SetForTenant(Tenant, "Documents", false, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        Writes(onGateway, Times.Once());
        Writes(offGateway, Times.Once());
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFeatureTheCatalogueDoesNotHoldIsNotFoundAndNothingIsRead()
    {
        var (service, gateway) = Create([], []);

        var set = await service.SetForTenant(Tenant, "Nothing", true, TestContext.Current.CancellationToken);

        set.IsFailure.ShouldBeTrue();
        Writes(gateway, Times.Never());
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheReadOfATenantTakesOnlyCurrentRowsThatAreNotDeleted()
    {
        var (service, gateway) = Create(["Documents"], []);

        (await service.ForTenant(Tenant, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        var read = gateway.Invocations.Single(call => call.Method.Name == nameof(IConfigurationGateway.Execute)
            && call.Method.GetGenericArguments()[0] == typeof(IEnumerable<TenantFeatureRow>));
        var conditions = Conditions((IDataCommand)read.Arguments[0]);
        conditions.ShouldContain(("TenantId", (object?)Tenant));
        conditions.ShouldContain(("IsCurrent", (object?)true));
        conditions.ShouldContain(("IsDeleted", (object?)false));
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheReadOfAnOrganizationTakesOnlyCurrentRowsThatAreNotDeleted()
    {
        var (service, gateway) = Create(["Documents"], ["Documents"]);

        (await service.ForOrganization(Finance, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        var read = gateway.Invocations.Single(call => call.Method.Name == nameof(IConfigurationGateway.Execute)
            && call.Method.GetGenericArguments()[0] == typeof(IEnumerable<OrganizationFeatureRow>));
        var conditions = Conditions((IDataCommand)read.Arguments[0]);
        conditions.ShouldContain(("OrganizationId", (object?)Finance));
        conditions.ShouldContain(("IsCurrent", (object?)true));
        conditions.ShouldContain(("IsDeleted", (object?)false));
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AGatewayThatIsDownFailsTheReadInsteadOfAnsweringOff()
    {
        var (service, _) = Create([], [], gatewayFails: true);

        var states = await service.ForTenant(Tenant, TestContext.Current.CancellationToken);

        states.IsFailure.ShouldBeTrue();
    }
}

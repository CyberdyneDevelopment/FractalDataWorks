using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy;
using Fdw.Services.Multitenancy.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Services.Organizations;
using Fdw.Services.Organizations.Configuration;
using Fdw.Services.Tenants;
using Fdw.Services.Tenants.Configuration;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>FDW-9990: what the organization writer refuses, and what it hands the organization domain to write.</summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class OrganizationWriterTests
{
    private static readonly Guid Tenant = Guid.Parse("99900000-0000-0000-0000-0000000000a1");
    private static readonly Guid Main = Guid.Parse("99900000-0000-0000-0000-000000000001");
    private static readonly Guid Sales = Guid.Parse("99900000-0000-0000-0000-000000000002");
    private static readonly Guid Workspace = Guid.Parse("99900000-0000-0000-0000-0000000000b1");

    private readonly OrganizationImplementationConfiguration _main =
        new() { Id = Main, Name = "Acme", Slug = "default", TenantId = Tenant, IsDefault = true, IsActive = true };

    private readonly OrganizationImplementationConfiguration _sales =
        new() { Id = Sales, Name = "Sales Team", Slug = "sales", TenantId = Tenant, IsActive = true, DefaultWorkspaceId = Workspace };

    private readonly Mock<IOrganizationConfigurationProvider> _organizations = new();
    private readonly Mock<IDomainRecordProvider<OrganizationDomainConfiguration>> _records = new();
    private readonly Mock<ITenantConfigurationProvider> _tenants = new();
    private readonly Mock<ICreatedWith<NewOrganization>> _workspaces = new();
    private readonly List<IOrganizationImplementationConfiguration> _made = [];

    public OrganizationWriterTests()
    {
        OrganizationImplementationConfiguration[] stored = [_main, _sales];
        _workspaces.SetupGet(w => w.Part).Returns(OrganizationParts.DefaultWorkspace);
        _workspaces.Setup(w => w.Check(It.IsAny<NewOrganization>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        _workspaces.Setup(w => w.Make(It.IsAny<NewOrganization>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        _tenants.Setup(t => t.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid id, CancellationToken _) =>
            (id == Tenant ? Result<ITenantImplementationConfiguration>.Succeeded(new NormalTenantConfiguration { Id = Tenant, Name = "Acme", Slug = "acme" }) : Result<ITenantImplementationConfiguration>.NoValue()));
        _organizations.Setup(o => o.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid id, CancellationToken _) =>
            (stored.SingleOrDefault(o => o.Id == id) is { } found ? Result<IOrganizationImplementationConfiguration>.Succeeded(found) : Result<IOrganizationImplementationConfiguration>.NoValue()));
        _records.Setup(o => o.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync((DomainQuery query, CancellationToken _) =>
            Result<ConfigurationPage<OrganizationDomainConfiguration>>.Succeeded(new ConfigurationPage<OrganizationDomainConfiguration>(
                query.Skip, query.Take, false,
                _ => stored.Select(o => new OrganizationDomainConfiguration { Id = o.Id, Name = o.Name, Slug = o.Slug, TenantId = o.TenantId, IsDefault = o.IsDefault }).ToAsyncEnumerable())));
        _organizations.Setup(o => o.Create(It.IsAny<IOrganizationImplementationConfiguration>(), "Organization", "Organization", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded())
            .Callback((IOrganizationImplementationConfiguration organization, string _, string _, string name, CancellationToken _) =>
            {
                organization.Name = name;
                _made.Add(organization);
            });
        _organizations.Setup(o => o.Change(It.IsAny<Guid>(), It.IsAny<Func<IOrganizationImplementationConfiguration, Result>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, Func<IOrganizationImplementationConfiguration, Result> change, CancellationToken _) =>
            {
                var record = stored.Single(o => o.Id == id);
                var changed = change(record);
                return !changed.IsSuccess ? changed.PassUp<IOrganizationImplementationConfiguration>() : Result<IOrganizationImplementationConfiguration>.Succeeded(record);
            });
        _organizations.Setup(o => o.Delete(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
    }

    private static readonly NewOrganizationWorkspace Default = new(Guid.NewGuid());

    private OrganizationWriter Writer() => new(_organizations.Object, _records.Object, _tenants.Object, [_workspaces.Object]);

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(" ", "beta", false, "ORGWRITER-20001")]
    [InlineData("Beta", "", false, "ORGWRITER-20002")]
    [InlineData("Beta", "SALES", false, "ORGWRITER-41000")]
    [InlineData("sales", "beta", false, "ORGWRITER-41000")]
    [InlineData("Beta", "sales team", false, "ORGWRITER-41000")]
    [InlineData("Beta", "beta", true, "ORGWRITER-41002")]
    public async Task AnOrganizationThatMayNotBeMadeIsRefusedWithItsOwnCodeAndNothingIsWritten(string name, string slug, bool isDefault, string code)
    {
        var made = await Writer().Create(new NewOrganization(Tenant, name, slug, Default, isDefault), TestContext.Current.CancellationToken);

        made.Messages[^1].Code.ShouldBe(code);
        _made.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnOrganizationOfATenantThatDoesNotExistIsRefused()
    {
        var made = await Writer().Create(new NewOrganization(Guid.NewGuid(), "Beta", "beta", Default), TestContext.Current.CancellationToken);

        made.IsFailure.ShouldBeTrue();
        made.Messages[^1].Code.ShouldEndWith("-30001");
        _made.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ANewOrganizationIsWrittenActiveInItsTenantWithTheWorkspaceTheRequestNames()
    {
        var made = await Writer().Create(new NewOrganization(Tenant, "Beta", "beta", Default) { DefaultWorkspaceId = Workspace }, TestContext.Current.CancellationToken);

        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        var written = _made.ShouldHaveSingleItem();
        written.Id.ShouldBe(made.ShouldHaveSucceeded());
        written.Name.ShouldBe("Beta");
        written.Slug.ShouldBe("beta");
        written.TenantId.ShouldBe(Tenant);
        written.IsActive.ShouldBeTrue();
        written.IsDefault.ShouldBeFalse();
        written.DefaultWorkspaceId.ShouldBe(Workspace);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARenameKeepsEveryPartItLeavesOut()
    {
        (await Writer().Update(Sales, new OrganizationChange("Sales Europe", null), TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _sales.Name.ShouldBe("Sales Europe");
        _sales.Slug.ShouldBe("sales");
        _sales.IsActive.ShouldBeTrue();
        _sales.DefaultWorkspaceId.ShouldBe(Workspace);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("acme", "ORGWRITER-41000")]
    [InlineData("Default", "ORGWRITER-41000")]
    [InlineData("  ", "ORGWRITER-20001")]
    public async Task ARenameToATextAnotherOrganizationHasOrToNothingIsRefused(string name, string code)
    {
        var renamed = await Writer().Update(Sales, new OrganizationChange(name, null), TestContext.Current.CancellationToken);

        renamed.Messages[^1].Code.ShouldBe(code);
        _sales.Name.ShouldBe("Sales Team");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ARenameToItsOwnSlugIsAllowed()
    {
        (await Writer().Update(Sales, new OrganizationChange("Sales", null), TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _sales.Name.ShouldBe("Sales");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheDefaultOrganizationIsNeverMadeInactiveOrDeleted()
    {
        var disabled = await Writer().Update(Main, new OrganizationChange(null, false), TestContext.Current.CancellationToken);
        var deleted = await Writer().Delete(Main, TestContext.Current.CancellationToken);

        disabled.Messages[^1].Code.ShouldBe("ORGWRITER-41001");
        deleted.Messages[^1].Code.ShouldBe("ORGWRITER-41001");
        _main.IsActive.ShouldBeTrue();
        _organizations.Verify(o => o.Delete(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnotherOrganizationIsMadeInactiveAndDeleted()
    {
        (await Writer().Update(Sales, new OrganizationChange(null, false), TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        (await Writer().Delete(Sales, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _sales.IsActive.ShouldBeFalse();
        _organizations.Verify(o => o.Delete(Sales, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOrganizationThatIsNotThereIsNotFound()
    {
        var missing = Guid.NewGuid();

        var changed = await Writer().Update(missing, new OrganizationChange("Beta", null), TestContext.Current.CancellationToken);
        var deleted = await Writer().Delete(missing, TestContext.Current.CancellationToken);

        changed.Messages[^1].Code.ShouldBe("ORGLOOKUP-30001");
        deleted.Messages[^1].Code.ShouldBe("ORGLOOKUP-30001");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOrganizationOfATypeTheHostDoesNotHaveIsRefusedAndNothingIsWritten()
    {
        var made = await Writer().Create(new NewOrganization(Tenant, "Beta", "beta", Default) { Type = "Unheard" }, TestContext.Current.CancellationToken);

        made.Messages[^1].Code.ShouldBe("ORGWRITER-20003");
        _made.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task RemovingAllOrganizationsOfATenantRemovesTheDefaultOneToo()
    {
        (await Writer().DeleteAll(Tenant, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _organizations.Verify(o => o.Delete(Main, It.IsAny<CancellationToken>()), Times.Once);
        _organizations.Verify(o => o.Delete(Sales, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task RemovingAllOrganizationsStopsAtTheFirstThatIsNotRemoved()
    {
        _organizations.Setup(o => o.Delete(Main, It.IsAny<CancellationToken>())).ReturnsAsync(Failure.From(new GenericMessage("the store is down")));

        (await Writer().DeleteAll(Tenant, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();

        _organizations.Verify(o => o.Delete(Sales, It.IsAny<CancellationToken>()), Times.Never);
    }
}

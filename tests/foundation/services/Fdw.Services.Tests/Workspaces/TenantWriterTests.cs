using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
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

/// <summary>FDW-9987: what the tenant writer refuses, and what it hands the tenant domain to write.</summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class TenantWriterTests
{
    private static readonly Guid Global = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
    private static readonly Guid Acme = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Platform = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");

    private readonly GlobalTenantConfiguration _global =
        new() { Id = Global, Name = "FDW", Slug = "fdw", Implementation = "Global", IsActive = true, PrimaryColor = "#112233", DarkModeDefault = true };

    private readonly NormalTenantConfiguration _acme =
        new() { Id = Acme, Name = "Acme", Slug = "acme", Implementation = "Normal", IsActive = true, ConnectionName = "AcmeDb" };

    // A System tenant made inactive, so only its implementation stops a delete.
    private readonly SystemTenantConfiguration _platform =
        new() { Id = Platform, Name = "Platform", Slug = "platform", Implementation = "System", IsActive = false };

    private readonly Mock<ITenantConfigurationProvider> _tenants = new();
    private readonly Mock<IOrganizationWriter> _organizationWriter = new();
    private readonly List<string> _order = [];

    public TenantWriterTests()
    {
        _organizationWriter.Setup(w => w.CheckParts(It.IsAny<NewOrganization>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        _organizationWriter.Setup(w => w.Create(It.IsAny<NewOrganization>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Guid.NewGuid()));
        ITenantImplementationConfiguration[] stored = [_global, _acme, _platform];
        _tenants.Setup(t => t.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<ITenantImplementationConfiguration>>.Succeeded(stored));
        _tenants.Setup(t => t.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid id, CancellationToken _) =>
            (stored.SingleOrDefault(t => t.Id == id) is { } found ? Result<ITenantImplementationConfiguration>.Succeeded(found) : Result<ITenantImplementationConfiguration>.NoValue()));
        _tenants.Setup(t => t.Get(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string text, CancellationToken _) =>
            (stored.SingleOrDefault(t => t.Name == text || t.Slug == text) is { } found ? Result<ITenantImplementationConfiguration>.Succeeded(found) : Result<ITenantImplementationConfiguration>.NoValue()));
        _tenants.Setup(t => t.Change(It.IsAny<Guid>(), It.IsAny<Func<ITenantImplementationConfiguration, Result>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, Func<ITenantImplementationConfiguration, Result> change, CancellationToken _) =>
            {
                var record = stored.Single(t => t.Id == id);
                var changed = change(record);
                return !changed.IsSuccess ? changed.PassUp<ITenantImplementationConfiguration>() : Result<ITenantImplementationConfiguration>.Succeeded(record);
            });
        _tenants.Setup(t => t.Delete(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded()).Callback(() => _order.Add("tenant"));
        _organizationWriter.Setup(w => w.DeleteAll(Acme, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded()).Callback(() => _order.Add("organization"));
    }

    private TenantWriter Writer() => new(_tenants.Object, _organizationWriter.Object, [new DefaultOrganizationOfTenant(_organizationWriter.Object)]);

    private static NewTenant New(string name = "Beta", string slug = "beta", string implementation = "Normal")
        => new(name, slug, null, null, implementation, "main", new NewOrganizationWorkspace(Guid.NewGuid()));

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("", "beta", "Normal", "TENANTWRITER-20001")]
    [InlineData("Beta", "", "Normal", "TENANTWRITER-20002")]
    [InlineData("Beta", "beta", "Unheard", "TENANTWRITER-20003")]
    [InlineData("Beta", "acme", "Normal", "TENANTWRITER-41000")]
    [InlineData("Beta", "ACME", "Normal", "TENANTWRITER-41000")]
    [InlineData("acme", "beta", "Normal", "TENANTWRITER-41000")]
    [InlineData("  ", "beta", "Normal", "TENANTWRITER-20001")]
    [InlineData("Beta", "beta", "Global", "TENANTWRITER-41002")]
    public async Task ATenantThatMayNotBeMadeIsRefusedWithItsOwnCodeAndNothingIsWritten(string name, string slug, string implementation, string code)
    {
        var made = await Writer().Create(New(name, slug, implementation), TestContext.Current.CancellationToken);

        made.Messages[^1].Code.ShouldBe(code);
        _tenants.Verify(
            t => t.Create(It.IsAny<ITenantImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Normal", typeof(NormalTenantConfiguration))]
    [InlineData("System", typeof(SystemTenantConfiguration))]
    public async Task ANewTenantIsWrittenAsItsImplementationWithTheGlobalTenantsColors(string implementation, Type record)
    {
        ITenantImplementationConfiguration? written = null;
        _tenants.Setup(t => t.Create(It.IsAny<ITenantImplementationConfiguration>(), "Tenant", implementation, "Beta", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded())
            .Callback((ITenantImplementationConfiguration tenant, string _, string _, string _, CancellationToken _) => written = tenant);

        var made = await Writer().Create(New(implementation: implementation), TestContext.Current.CancellationToken);

        made.HasSucceeded(out var madeValue).ShouldBeTrue(made.CurrentMessage);
        written.ShouldNotBeNull().ShouldBeOfType(record);
        written.Id.ShouldBe(madeValue);
        written.Slug.ShouldBe("beta");
        written.IsActive.ShouldBeTrue();
        written.PrimaryColor.ShouldBe("#112233");
        written.DarkModeDefault.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARenameToANameOrSlugAnotherTenantHasIsRefusedAndItsOwnNameIsNot()
    {
        var taken = await Writer().Update(Acme, new TenantChange(Name: "FDW", IsActive: null, ConnectionName: null), TestContext.Current.CancellationToken);
        var own = await Writer().Update(Acme, new TenantChange(Name: "ACME", IsActive: null, ConnectionName: null), TestContext.Current.CancellationToken);

        taken.Messages[^1].Code.ShouldBe("TENANTWRITER-41000");
        own.IsSuccess.ShouldBeTrue(own.CurrentMessage);
        _acme.Name.ShouldBe("ACME");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AChangeKeepsEveryPartItLeavesOut()
    {
        (await Writer().Update(Acme, new TenantChange(Name: "Acme Two", IsActive: null, ConnectionName: null), TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _acme.Name.ShouldBe("Acme Two");
        _acme.IsActive.ShouldBeTrue();
        _acme.ConnectionName.ShouldBe("AcmeDb");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheGlobalTenantIsNeverMadeInactiveOrDeleted()
    {
        var made = await Writer().Update(Global, new TenantChange(Name: null, IsActive: false, ConnectionName: null), TestContext.Current.CancellationToken);
        var deleted = await Writer().Delete(Global, TestContext.Current.CancellationToken);

        made.Messages[^1].Code.ShouldBe("TENANTWRITER-41001");
        deleted.Messages[^1].Code.ShouldBe("TENANTWRITER-41005");
        _global.IsActive.ShouldBeTrue();
        _order.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ASystemTenantIsNeverDeletedNorMarkedDeleted()
    {
        var deleted = await Writer().Delete(Platform, TestContext.Current.CancellationToken);
        var marked = await Writer().SetDeleted(Platform, true, TestContext.Current.CancellationToken);

        deleted.Messages[^1].Code.ShouldBe("TENANTWRITER-41005");
        marked.Messages[^1].Code.ShouldBe("TENANTWRITER-41005");
        _order.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task RemovingATenantRemovesItsOrganizationsFirst()
    {
        (await Writer().Delete(Acme, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _order.ShouldBe(["organization", "tenant"]);
    }

    private void Deleted(params ITenantImplementationConfiguration[] tenants)
        => _tenants.Setup(t => t.GetDeleted(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<ITenantImplementationConfiguration>>.Succeeded(tenants));

    private static readonly Guid Gone = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000009");

    private static NormalTenantConfiguration Departed(string name = "Gone", string slug = "gone")
        => new() { Id = Gone, Name = name, Slug = slug, Implementation = "Normal" };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnActiveTenantAndTheGlobalTenantAreNotMarkedDeletedAndADisabledOneIs()
    {
        var active = await Writer().SetDeleted(Acme, true, TestContext.Current.CancellationToken);
        var global = await Writer().SetDeleted(Global, true, TestContext.Current.CancellationToken);
        _order.ShouldBeEmpty();
        _acme.IsActive = false;
        var disabled = await Writer().SetDeleted(Acme, true, TestContext.Current.CancellationToken);

        active.Messages[^1].Code.ShouldBe("TENANTWRITER-41004");
        global.Messages[^1].Code.ShouldBe("TENANTWRITER-41005");
        disabled.IsSuccess.ShouldBeTrue(disabled.CurrentMessage);
        _order.ShouldBe(["tenant"], "its organizations stay, so it can be brought back");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATenantAlreadyInTheStateAskedForSucceedsAndNothingIsWritten()
    {
        Deleted(Departed());

        (await Writer().SetDeleted(Gone, true, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        (await Writer().SetDeleted(Acme, false, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _order.ShouldBeEmpty();
        _tenants.Verify(t => t.Restore(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATenantThatNeverWasIsNotFoundWhicheverStateIsAskedFor(bool isDeleted)
    {
        Deleted(Departed());

        var result = await Writer().SetDeleted(Guid.NewGuid(), isDeleted, TestContext.Current.CancellationToken);

        FailureCategory.IsMissing(result).ShouldBeTrue(result.CurrentMessage);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Gone", "acme")]
    [InlineData("ACME", "gone")]
    [InlineData("acme", "gone")]
    public async Task ADeletedTenantWhoseNameOrSlugWasTakenSinceIsNotBroughtBack(string name, string slug)
    {
        Deleted(Departed(name, slug));

        var result = await Writer().SetDeleted(Gone, false, TestContext.Current.CancellationToken);

        result.Messages[^1].Code.ShouldBe("TENANTWRITER-41000");
        _tenants.Verify(t => t.Restore(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADeletedTenantIsBroughtBackThroughTheTenantDomain()
    {
        var departed = Departed();
        Deleted(departed);
        _tenants.Setup(t => t.Restore(Gone, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ITenantImplementationConfiguration>.Succeeded(departed));

        (await Writer().SetDeleted(Gone, false, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _tenants.Verify(t => t.Restore(Gone, It.IsAny<CancellationToken>()), Times.Once);
    }
}

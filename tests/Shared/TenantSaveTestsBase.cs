using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Tests.Shared;

/// <summary>FDW-10939, FDW-10946: a write by name alone under a system context never changes another tenant's member of the name.</summary>
/// <typeparam name="TImplementation">The domain's implementation contract.</typeparam>
/// <typeparam name="TDomain">The domain's record.</typeparam>
public abstract class TenantSaveTestsBase<TImplementation, TDomain>
    where TImplementation : IImplementationConfiguration
    where TDomain : DomainConfiguration, new()
{
    private const string Kind = "Held";
    private const string Name = "warehouse";

    private static readonly Guid Acme = Guid.Parse("10939000-0000-0000-0000-0000000000a1");
    private static readonly Guid Beta = Guid.Parse("10939000-0000-0000-0000-0000000000b2");
    private static readonly Guid Stored = Guid.Parse("10939000-0000-0000-0000-000000000001");

    private readonly string _domain;
    private readonly List<Guid> _saved = [];

    /// <summary>Initializes a new instance of the <see cref="TenantSaveTestsBase{TImplementation, TDomain}"/> class.</summary>
    /// <param name="domain">The domain, which is also its table.</param>
    protected TenantSaveTestsBase(string domain) => _domain = domain;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASaveUnderASystemContextMakesTheTenantsOwnMemberAndLeavesTheOther()
    {
        var rows = TenantRows<TDomain>.UnderASystemContextOf(Acme, _domain, (Row(), Beta));

        var saved = await Save(rows);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        var added = rows.Added.ShouldHaveSingleItem();
        added.Name.ShouldBe(Name);
        added.Id.ShouldNotBe(Stored);
        _saved.ShouldBe([added.Id]);
        rows.Closed.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASaveUnderASystemContextIsRefusedForANameASharedMemberHas()
        => await ChangesNothing(TenantRows<TDomain>.UnderASystemContextOf(Acme, _domain, (Row(), PlatformTenants.GlobalTenant)));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASaveByAPersonOfTheGlobalTenantIsRefusedForANameAnotherTenantHas()
        => await ChangesNothing(TenantRows<TDomain>.ActingIn(PlatformTenants.GlobalTenant, _domain, (Row(), Beta)));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnUpdateUnderASystemContextIsRefusedForANameASharedMemberHas()
    {
        var rows = TenantRows<TDomain>.UnderASystemContextOf(Acme, _domain, (Row(), PlatformTenants.GlobalTenant));

        var updated = await Registered(rows).Update(Record(), _domain, Kind, Name, TestContext.Current.CancellationToken);

        updated.Messages[^1].Code.ShouldBe("SERVICES-41065");
        NothingWritten(updated, rows);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnUpdateUnderASystemContextFindsNoMemberForANameOnlyAnotherTenantHas()
    {
        var rows = TenantRows<TDomain>.UnderASystemContextOf(Acme, _domain, (Row(), Beta));

        NothingWritten(await Registered(rows).Update(Record(), _domain, Kind, Name, TestContext.Current.CancellationToken), rows);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADeleteUnderASystemContextLeavesTheMembersOfOtherTenants()
    {
        var rows = TenantRows<TDomain>.UnderASystemContextOf(Acme, _domain, (Row(), Beta), (Row(), PlatformTenants.GlobalTenant));

        NothingWritten(await Registered(rows).Delete(Name, TestContext.Current.CancellationToken), rows);
    }

    /// <summary>Makes the domain's provider over a table.</summary>
    /// <param name="rows">The table.</param>
    /// <returns>The provider.</returns>
    private protected abstract DomainConfigurationProviderBase<TImplementation, TDomain> Provider(TenantRows<TDomain> rows);

    /// <summary>Makes a record without an Id.</summary>
    /// <returns>The record.</returns>
    private protected abstract TImplementation Record();

    private TDomain Row() => new() { Id = Stored, Name = Name, Domain = _domain, Implementation = Kind };

    private async Task ChangesNothing(TenantRows<TDomain> rows)
    {
        var saved = await Save(rows);

        saved.Messages[^1].Code.ShouldBe("SERVICES-41065");
        NothingWritten(saved, rows);
    }

    private void NothingWritten(IGenericResult answer, TenantRows<TDomain> rows)
    {
        answer.IsFailure.ShouldBeTrue();
        _saved.ShouldBeEmpty();
        rows.Added.ShouldBeEmpty();
        rows.Closed.ShouldBeEmpty();
    }

    private Task<IGenericResult> Save(TenantRows<TDomain> rows)
        => Registered(rows).Save(Record(), _domain, Kind, Name, TestContext.Current.CancellationToken);

    private DomainConfigurationProviderBase<TImplementation, TDomain> Registered(TenantRows<TDomain> rows)
    {
        var implementation = new Mock<IConfigurationWriteParticipant<TImplementation>>();
        implementation.SetupGet(p => p.ConfigurationType).Returns(Record().GetType());
        implementation.Setup(p => p.Save(
                It.IsAny<TImplementation>(), It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(),
                It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback((TImplementation record, IDataContainer _, IReadOnlyDictionary<string, object?> _, ConfigurationWriteScope _, CancellationToken _) => _saved.Add(record.Id))
            .ReturnsAsync(GenericResult<ConfigurationWriteResult>.Success(new ConfigurationWriteResult([], null)));

        var provider = Provider(rows);
        var registered = provider.Register(Kind, implementation.Object);
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        return provider;
    }
}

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
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Fdw.Services.Notifications.System;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Notifications.Tests;

/// <summary>FDW-10946: the writes of a notification channel by a name another tenant has.</summary>
public sealed class NotificationTenantSaveTests : TenantSaveTestsBase<INotificationImplementationConfiguration, NotificationDomainConfiguration>
{
    private const string Domain = "Notification";
    private const string Kind = "System";
    private const string Name = "ops-alerts";

    private static readonly Guid Acme = Guid.Parse("10946000-0000-0000-0000-0000000000a1");
    private static readonly Guid Beta = Guid.Parse("10946000-0000-0000-0000-0000000000b2");
    private static readonly Guid AcmeChannel = Guid.Parse("10946000-0000-0000-0000-000000000001");
    private static readonly Guid BetaChannel = Guid.Parse("10946000-0000-0000-0000-000000000002");
    private static readonly Guid SharedChannel = Guid.Parse("10946000-0000-0000-0000-000000000003");

    private readonly List<Guid> _written = [];

    public NotificationTenantSaveTests()
        : base(Domain)
    {
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASaveUnderASystemContextChangesTheTenantsOwnChannel()
    {
        var rows = TenantRows<NotificationDomainConfiguration>.UnderASystemContextOf(Acme, Domain, (Channel(AcmeChannel), Acme), (Channel(BetaChannel), Beta));

        var saved = await Channels(rows).Save(Record(), Domain, Kind, Name, TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        _written.ShouldBe([AcmeChannel]);
        rows.Added.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnUpdateUnderASystemContextChangesTheTenantsOwnChannel()
    {
        var rows = TenantRows<NotificationDomainConfiguration>.UnderASystemContextOf(Acme, Domain, (Channel(AcmeChannel), Acme), (Channel(BetaChannel), Beta));

        var updated = await Channels(rows).Update(Record(), Domain, Kind, Name, TestContext.Current.CancellationToken);

        updated.IsSuccess.ShouldBeTrue(updated.CurrentMessage);
        _written.ShouldBe([AcmeChannel]);
        rows.Added.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADeleteUnderASystemContextClosesTheTenantsOwnChannelOnly()
    {
        var rows = TenantRows<NotificationDomainConfiguration>.UnderASystemContextOf(
            Acme, Domain, (Channel(AcmeChannel), Acme), (Channel(BetaChannel), Beta), (Channel(SharedChannel), PlatformTenants.GlobalTenant));

        var deleted = await Channels(rows).Delete(Name, TestContext.Current.CancellationToken);

        deleted.IsSuccess.ShouldBeTrue(deleted.CurrentMessage);
        rows.Closed.ShouldBe([AcmeChannel]);
    }

    private protected override DomainConfigurationProviderBase<INotificationImplementationConfiguration, NotificationDomainConfiguration> Provider(
        TenantRows<NotificationDomainConfiguration> rows)
    {
        var writer = new Mock<IDescriptionWriter>();
        writer.SetReturnsDefault(Task.FromResult(GenericResult.Success()));
        return new NotificationConfigurationProvider(
            NullLogger<NotificationConfigurationProvider>.Instance, rows.Gateways, TenantRows<NotificationDomainConfiguration>.Store,
            TenantRows<NotificationDomainConfiguration>.Schema, Domain, writer.Object, Mock.Of<IDescriptionReader>(), Mock.Of<IDescriptionQueries>());
    }

    private protected override INotificationImplementationConfiguration Record() => new SystemNotificationConfiguration();

    private static NotificationDomainConfiguration Channel(Guid id) => new() { Id = id, Name = Name, Domain = Domain, Implementation = Kind };

    private DomainConfigurationProviderBase<INotificationImplementationConfiguration, NotificationDomainConfiguration> Channels(TenantRows<NotificationDomainConfiguration> rows)
    {
        var implementation = new Mock<IConfigurationWriteParticipant<INotificationImplementationConfiguration>>();
        implementation.SetupGet(p => p.ConfigurationType).Returns(typeof(SystemNotificationConfiguration));
        implementation.Setup(p => p.Save(
                It.IsAny<INotificationImplementationConfiguration>(), It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(),
                It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback((INotificationImplementationConfiguration record, IDataContainer _, IReadOnlyDictionary<string, object?> _, ConfigurationWriteScope _, CancellationToken _) => _written.Add(record.Id))
            .ReturnsAsync(GenericResult<ConfigurationWriteResult>.Success(new ConfigurationWriteResult([], null)));
        implementation.Setup(p => p.Delete(
                It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());

        var provider = Provider(rows);
        var registered = provider.Register(Kind, implementation.Object);
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        return provider;
    }
}

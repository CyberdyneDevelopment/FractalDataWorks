using System;
using System.Collections.Generic;
using System.Threading;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Configuration;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Connections.MsSql;
using Fdw.Services.Configuration;
using Fdw.Services.Settings;
using Fdw.Services.Settings.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// The data gateway resolves a connection with no caller to ask for (<c>DataGatewayService.ResolveConnectionType</c>, before every cached command), and the connection health monitor
/// and the health check read every connection in the system context (<c>ConnectionHealthMonitorWorker</c>, <c>ConnectionsHealthCheckable</c>); a read of a connection takes its
/// description (FDW-6208, FDW-8146). With nobody authenticated, or a tenant-less system context, <c>DescriptionService.Language()</c> asks for the <c>DescriptionLanguage</c>
/// setting with no tenant, which the real <c>DefaultEffectiveSettingsProvider</c> answers from the SERVER setting alone. These tests run the real connection provider, query
/// parts, description service and settings provider (only the tables are stand-ins) to prove both sides: the read of a connection answers when the server setting is stated,
/// and fails with <c>DescriptionLanguageNotStated</c> when it is not.
/// </summary>
[Trait("Category", "Descriptions")]
public sealed class ConnectionLoadWithoutACallerTests
{
    private static readonly Guid Warehouse = Guid.Parse("00000000-0000-0000-0000-0000000000d1");

    private readonly Mock<IServerSettingConfigurationProvider> _server = new(MockBehavior.Strict);
    private readonly Mock<ITenantSettingConfigurationProvider> _tenant = new(MockBehavior.Strict);
    private readonly Mock<IRoleSettingConfigurationProvider> _role = new(MockBehavior.Strict);
    private readonly Mock<IDescriptionConfigurationProvider> _descriptions = new(MockBehavior.Strict);

    // The read with no caller: the connection provider holding one connection, over the real query parts, description service and settings provider, and nobody
    // authenticated.
    private ConnectionConfigurationProvider Reader()
    {
        PocoMapperCollection.RegisterMember(new DomainConfigurationPocoMapper());
        var record = new MsSqlConnectionConfiguration { Id = Warehouse, Name = "warehouse" };
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns((IAuthenticationContext?)null);
        var gateway = new Mock<IConfigurationGateway>();
        gateway
            .Setup(g => g.Execute<IEnumerable<ConnectionDomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<ConnectionDomainConfiguration>>.Success(
                [new ConnectionDomainConfiguration { Id = record.Id, Name = record.Name, Domain = "Connection", Implementation = "Held" }]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(g => g.KeyChunkSize).Returns(100);
        gateways.Setup(g => g.Get("PlatformConfiguration")).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        var settings = new DefaultEffectiveSettingsProvider(_server.Object, _tenant.Object, _role.Object, NullLogger<DefaultEffectiveSettingsProvider>.Instance);
        var descriptions = new DescriptionService(_descriptions.Object, settings, gateways.Object, accessor.Object, 4000, new Fdw.Services.Descriptions.DefaultDescriptionServiceType(), null, NullLogger<DescriptionService>.Instance);
        var queries = new DescriptionQueries(
            descriptions, descriptions, gateways.Object, Mock.Of<IServiceScopeFactory>(), accessor.Object, Mock.Of<ITypeOption>(), "Description");
        var implementation = new Mock<IImplementationConfigurationProvider<IConnectionImplementationConfiguration>>();
        implementation.Setup(p => p.Get(record.Id, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(record));
        var provider = new ConnectionConfigurationProvider(
            NullLogger<ConnectionConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "conn", "Connection", new Lazy<Fdw.Services.Configuration.IConfigurationPlacement>(() => new Fdw.Services.Configuration.UnavailablePlacement()), descriptions, queries, new Fdw.Services.Configuration.UnavailableAppLinks(), new Lazy<IConnectionPurposeGate>(() => new PurposeGateDouble()));
        provider.Register("Held", implementation.Object).IsSuccess.ShouldBeTrue();
        return provider;
    }

    private void TheServerSettingIs(ServerSettingImplementationConfiguration? setting)
    {
        // A setting with no value row is looked up as a record (FDW-8119): there is none.
        _server.Setup(s => s.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ConfigurationPage<DomainConfiguration>>.Success(
                new ConfigurationPage<DomainConfiguration>(0, 1, false, _ => AsyncEnumerable.Empty<DomainConfiguration>())));
        _server
            .Setup(s => s.Get(SettingDefinitions.DescriptionLanguage, It.IsAny<CancellationToken>()))
            .ReturnsAsync(setting is null
                ? GenericResult<IServerSettingImplementationConfiguration>.Success(null!)
                : GenericResult<IServerSettingImplementationConfiguration>.Success(setting));
    }

    private static ServerSettingImplementationConfiguration Stated(string language)
        => new() { Name = SettingDefinitions.DescriptionLanguage, SettingValue = language, DataType = "String", IsActive = true };

    private static async IAsyncEnumerable<DescriptionDomainConfiguration> Stream(IEnumerable<DescriptionDomainConfiguration> rows)
    {
        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadWithNoCallerAnswersWhenTheServerSettingIsStatedAndNeverReadsATenantOrRoleSetting()
    {
        TheServerSettingIs(Stated("en-US"));
        _descriptions
            .Setup(d => d.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<ConfigurationPage<DescriptionDomainConfiguration>>.Success(
                new ConfigurationPage<DescriptionDomainConfiguration>(0, int.MaxValue - 1, false, _ => Stream(
                [
                    new DescriptionDomainConfiguration
                    {
                        Name = "Connection/Text/00000000-0000-0000-0000-0000000000d1/en-US/1", DescriptionType = "Connection", DescriptionSubType = "Text",
                        ThingId = Warehouse, Language = "en-US", Ordinal = 1, ThingName = "warehouse", Text = "The warehouse database",
                    },
                ]))));

        var read = await Reader().Get(Warehouse, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldNotBeNull().Description.ShouldBe("The warehouse database");
        _tenant.VerifyNoOtherCalls();
        _role.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadWithNoCallerFailsWithLanguageNotStatedWhenTheServerSettingIsMissingAndReadsNoDescription()
    {
        TheServerSettingIs(null);

        var read = await Reader().Get(Warehouse, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Code!.Name.ShouldBe("DescriptionLanguageNotStated");
        _descriptions.VerifyNoOtherCalls();
        _tenant.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadWithNoCallerFailsWithLanguageNotStatedWhenTheServerSettingIsInactive()
    {
        var inactive = Stated("en-US");
        inactive.IsActive = false;
        TheServerSettingIs(inactive);

        var read = await Reader().Get(Warehouse, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Code!.Name.ShouldBe("DescriptionLanguageNotStated");
        _descriptions.VerifyNoOtherCalls();
    }
}

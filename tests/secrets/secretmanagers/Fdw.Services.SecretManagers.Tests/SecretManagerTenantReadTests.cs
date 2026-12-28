using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.TestDouble;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.SecretManagers.Tests;

/// <summary>FDW-10949: the platform's secret manager is found by name under a system context with a tenant.</summary>
public sealed class SecretManagerTenantReadTests
{
    private const string Domain = "SecretManager";
    private const string Kind = "Synthetic";
    private const string Name = "vault";

    private static readonly Guid Acme = Guid.Parse("10949000-0000-0000-0000-0000000000a1");
    private static readonly Guid Stored = Guid.Parse("10949000-0000-0000-0000-000000000004");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ASecretManagerOfTheSystemTenantIsFoundUnderATenant()
    {
        var rows = TenantRows<DomainConfiguration>.UnderASystemContextOf(
            Acme, Domain, (new DomainConfiguration { Id = Stored, Name = Name, Domain = Domain, Implementation = Kind }, PlatformTenants.SystemTenant));
        var implementation = new Mock<IImplementationConfigurationProvider<ISecretManagerImplementationConfiguration>>();
        implementation.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, int _, CancellationToken _) =>
                GenericResult<ISecretManagerImplementationConfiguration>.Success(new SyntheticSecretManagerConfiguration { Id = id }));
        var provider = new SecretManagerConfigurationProvider(
            NullLogger<SecretManagerConfigurationProvider>.Instance, rows.Gateways, TenantRows<DomainConfiguration>.Store, TenantRows<DomainConfiguration>.Schema, Domain,
            Mock.Of<IDescriptionWriter>(), Mock.Of<IDescriptionQueries>());
        provider.Register(Kind, implementation.Object).IsSuccess.ShouldBeTrue();

        var read = await provider.Get(Name, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldNotBeNull().Id.ShouldBe(Stored);
    }
}

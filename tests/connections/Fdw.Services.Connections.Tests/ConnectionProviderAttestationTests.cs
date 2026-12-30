using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.TestDouble;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// FDW-9302: <see cref="ConnectionProvider"/> opens a stored connection whose credential names a secret the platform did not mint
/// only when a platform administrator stated the reference (<c>SecretReferenceStatedBy</c>), however the connection is asked for,
/// and never stamps a row itself. A connection that reads no secret, or whose secrets the platform stored, is opened as before.
/// </summary>
/// <remarks>
/// The refusal is made in the one place every stored connection passes, from the credential slots the connection's own type
/// reports, so the probe type (a manager and key in the description) stands for any kind: what a kind adds is which of its
/// fields are credentials, and each kind's own test of that is in reference-servicetypes.
/// </remarks>
public sealed class ConnectionProviderAttestationTests
{
    private static readonly Guid Admin = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");

    private const string ExternalReference = "CompanyVault|prod-warehouse-sql-password";
    private const string MintedReference = "MsSqlSecrets|Connection-0123456789abcdef0123456789abcdef-SecretKeyName";
    private const string NoSecret = "CompanyVault|";

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public async Task AnExternalReferenceNoAdministratorStatedIsRefusedByNameAndNothingIsBuilt()
    {
        var fixture = new Fixture(Row("unstamped", ExternalReference, statedBy: null));

        var result = await fixture.Provider.Get("unstamped", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Code!.Name.ShouldBe("SecretReferenceNotAttested");
        fixture.Built.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public async Task AnExternalReferenceNoAdministratorStatedIsRefusedByIdAndByConfiguration()
    {
        var row = Row("unstamped", ExternalReference, statedBy: null);
        var fixture = new Fixture(row);

        var byId = await fixture.Provider.Get(row.Id, TestContext.Current.CancellationToken);
        var byConfiguration = await fixture.Provider.Get(row, TestContext.Current.CancellationToken);

        byId.Code!.Name.ShouldBe("SecretReferenceNotAttested");
        byConfiguration.Code!.Name.ShouldBe("SecretReferenceNotAttested");
        fixture.Built.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public async Task AnEmptyStampIsNoStamp()
    {
        var fixture = new Fixture(Row("empty", ExternalReference, statedBy: Guid.Empty));

        var result = await fixture.Provider.Get("empty", TestContext.Current.CancellationToken);

        result.Code!.Name.ShouldBe("SecretReferenceNotAttested");
        fixture.Built.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public async Task AnExternalReferenceAnAdministratorStatedIsBuilt()
    {
        var fixture = new Fixture(Row("stamped", ExternalReference, statedBy: Admin));

        var result = await fixture.Provider.Get("stamped", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        fixture.Built.ShouldBe(["stamped"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public async Task AReferenceThePlatformMintedNeedsNoStamp()
    {
        var fixture = new Fixture(Row("stored", MintedReference, statedBy: null));

        var result = await fixture.Provider.Get("stored", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        fixture.Built.ShouldBe(["stored"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public async Task AConnectionThatNamesNoSecretKeyNeedsNoStampAndIsRefusedForTheSecretItLacks()
    {
        var fixture = new Fixture(Row("keyless", NoSecret, statedBy: null));

        var result = await fixture.Provider.Get("keyless", TestContext.Current.CancellationToken);

        result.Code!.Name.ShouldBe("CredentialNotSet");
        fixture.Built.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public async Task TheListLeavesAnUnstampedExternalReferenceOutAndBuildsTheRest()
    {
        var fixture = new Fixture(
            Row("unstamped", ExternalReference, statedBy: null),
            Row("stamped", ExternalReference, statedBy: Admin),
            Row("stored", MintedReference, statedBy: null));

        var result = await fixture.Provider.Get(TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Select(c => c.Name).ShouldBe(["stamped", "stored"]);
        fixture.Built.ShouldBe(["stamped", "stored"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public async Task ARefusedConnectionIsNeverStampedOnTheWayPast()
    {
        var row = Row("unstamped", ExternalReference, statedBy: null);
        var fixture = new Fixture(row);

        await fixture.Provider.Get("unstamped", TestContext.Current.CancellationToken);
        await fixture.Provider.Get(row.Id, TestContext.Current.CancellationToken);

        row.SecretReferenceStatedBy.ShouldBeNull();
    }

    private static MockConnectionConfiguration Row(string name, string reference, Guid? statedBy) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Domain = "Connection",
        Implementation = SecretProbeConnectionType.OptionName,
        Description = reference,
        SecretReferenceStatedBy = statedBy,
    };

    // A provider over stored connections; each build is recorded by name.
    private sealed class Fixture
    {
        public Fixture(params MockConnectionConfiguration[] rows)
        {
            Rows = [.. rows];
            var all = Rows.Cast<IConnectionImplementationConfiguration>().ToList();

            var store = new Mock<IDomainConfigurationProvider<IConnectionImplementationConfiguration>>();
            store.Setup(s => s.Get(It.IsAny<string>(), ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string name, int _, ConfigurationReadOptions _, CancellationToken _) => Result<IConnectionImplementationConfiguration>.Succeeded(
                    all.Single(c => string.Equals(c.Name, name, StringComparison.Ordinal))));
            store.Setup(s => s.Get(It.IsAny<Guid>(), ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid id, int _, ConfigurationReadOptions _, CancellationToken _) => Result<IConnectionImplementationConfiguration>.Succeeded(
                    all.Single(c => c.Id == id)));
            store.Setup(s => s.Get(ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IReadOnlyList<IConnectionImplementationConfiguration>>.Succeeded(all));

            var implementation = new Mock<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>>();
            implementation.Setup(i => i.Create(It.IsAny<IConnectionImplementationConfiguration>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IConnectionImplementationConfiguration configuration, CancellationToken _) =>
                {
                    Built.Add(configuration.Name);
                    return Result<IGenericConnection>.Succeeded(Mock.Of<IGenericConnection>(connection => connection.Name == configuration.Name));
                });

            Provider = new ConnectionProvider(new DisabledStatesDouble(), new PurposeGateDouble(), NullLogger<ConnectionProvider>.Instance);
            Provider.Register(store.Object).IsSuccess.ShouldBeTrue();
            Provider.Register(SecretProbeConnectionType.OptionName, () => implementation.Object).IsSuccess.ShouldBeTrue();
        }

        public ConnectionProvider Provider { get; }

        public List<MockConnectionConfiguration> Rows { get; }

        public List<string> Built { get; } = [];
    }
}

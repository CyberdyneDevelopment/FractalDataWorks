using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// FDW-10801: <see cref="ConnectionProvider"/> refuses a connection that serves a purpose for general use, before it asks a factory for anything, and gives it to the
/// faces that serve a purpose and to the administration of connections.
/// </summary>
[Trait("Category", "Security")]
public sealed class ConnectionProviderPurposeTests
{
    private const string Implementation = "PurposeTestImplementation";
    private static readonly Guid PurposedId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OrdinaryId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid PlatformId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AConnectionThatServesAPurposeIsRefusedHoweverItIsAskedForAndNoFactoryIsAsked()
    {
        var token = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        ConnectionProvider general = fixture.Provider;
        IDataConnectionProvider data = fixture.Provider;

        Refused(await general.Get("records", token));
        Refused(await general.Get(PurposedId, token));
        Refused(await general.Get(fixture.Configurations.Single(c => c.Id == PurposedId), token));
        Refused(await data.Get("records", token));
        Refused(await data.Get(PurposedId, token));

        fixture.Built.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheListOfEveryConnectionLeavesItOut()
    {
        var fixture = new Fixture();

        var listed = await ((IConnectionProvider)fixture.Provider).Get(TestContext.Current.CancellationToken);

        listed.IsSuccess.ShouldBeTrue(listed.CurrentMessage);
        fixture.Built.ShouldBe(["ordinary"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheDocumentFacesAndTheAdministrationOpenIt()
    {
        var token = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        IDocumentConnectionProvider documents = fixture.Provider;
        IAdministeredConnectionProvider administered = fixture.Provider;

        (await documents.Get("records", token)).IsSuccess.ShouldBeTrue();
        (await documents.Get(PurposedId, token)).IsSuccess.ShouldBeTrue();
        (await administered.Get("records", token)).IsSuccess.ShouldBeTrue();
        (await administered.Get(PurposedId, token)).IsSuccess.ShouldBeTrue();
        (await administered.Get(fixture.Configurations.Single(c => c.Id == PurposedId), token)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADisabledConnectionIsRefusedOnTheDocumentFacesAndToTheAdministrationToo()
    {
        var token = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        fixture.States.Disabled(PurposedId, "three failed runs in a row");

        var document = await ((IDocumentConnectionProvider)fixture.Provider).Get("records", token);
        var administered = await ((IAdministeredConnectionProvider)fixture.Provider).Get("records", token);

        document.Code.ShouldNotBeNull().Name.ShouldBe("ConnectionDisabled");
        administered.Code.ShouldNotBeNull().Name.ShouldBe("ConnectionDisabled");
        fixture.Built.ShouldBeEmpty();
    }

    // FDW-10819
    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheConnectionOfThePlatformsRowsIsRefusedHoweverItIsAskedForAndOpenedForThePlatform()
    {
        var token = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        ConnectionProvider general = fixture.Provider;
        IDataConnectionProvider data = fixture.Provider;
        IPlatformConnectionProvider platform = fixture.Provider;

        foreach (var refused in new Result[]
        {
            (await general.Get("operations", token)).WithoutValue(),
            (await general.Get(PlatformId, token)).WithoutValue(),
            (await data.Get("operations", token)).WithoutValue(),
            (await data.Get(PlatformId, token)).WithoutValue(),
            (await data.Get<IDataConnection>("operations", token)).WithoutValue(),
        })
        {
            refused.IsFailure.ShouldBeTrue();
            refused.CurrentMessage.ShouldBe($"'{PlatformId}' holds the platform's rows");
        }

        fixture.Built.ShouldBeEmpty();
        (await platform.Get("operations", token)).IsSuccess.ShouldBeTrue();
        (await platform.Get(PlatformId, token)).IsSuccess.ShouldBeTrue();
        fixture.Built.ShouldBe(["operations", "operations"]);
    }

    // FDW-10819
    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThePlatformIsRefusedAConnectionThatServesAPurposeAndADisabledOne()
    {
        var token = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        fixture.States.Disabled(PlatformId, "three failed runs in a row");
        IPlatformConnectionProvider platform = fixture.Provider;

        Refused(await platform.Get("records", token));
        Refused(await platform.Get(PurposedId, token));
        (await platform.Get(PlatformId, token)).Code.ShouldNotBeNull().Name.ShouldBe("ConnectionDisabled");
        fixture.Built.ShouldBeEmpty();
    }

    // FDW-10829
    [Fact]
    [Trait("Priority", "P0")]
    public async Task AConnectionForGeneralUseKeepsItsSessionsInItsDatabaseHoweverItIsAskedFor()
    {
        var token = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        ConnectionProvider general = fixture.Provider;
        IDataConnectionProvider data = fixture.Provider;
        var ordinary = fixture.Configurations.Single(c => c.Id == OrdinaryId);

        (await general.Get("ordinary", token)).IsSuccess.ShouldBeTrue();
        (await general.Get(OrdinaryId, token)).IsSuccess.ShouldBeTrue();
        (await fixture.Provider.Get(ordinary, token)).IsSuccess.ShouldBeTrue();
        (await data.Get("ordinary", token)).IsSuccess.ShouldBeTrue();
        (await data.Get(OrdinaryId, token)).IsSuccess.ShouldBeTrue();
        (await data.Get<IDataConnection>("ordinary", token)).IsSuccess.ShouldBeTrue();
        fixture.Limited.Count.ShouldBe(6);

        fixture.Configurations.RemoveAll(c => c.Id != OrdinaryId);
        (await fixture.Provider.Get(token)).IsSuccess.ShouldBeTrue();
        fixture.Limited.Count.ShouldBe(7);
    }

    // FDW-10829
    [Fact]
    [Trait("Priority", "P0")]
    public async Task AConnectionForAPurposeAnAdministratorOrThePlatformIsNotLimited()
    {
        var token = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        IDocumentConnectionProvider documents = fixture.Provider;
        IAdministeredConnectionProvider administered = fixture.Provider;
        IPlatformConnectionProvider platform = fixture.Provider;

        (await documents.Get("records", token)).IsSuccess.ShouldBeTrue();
        (await administered.Get("ordinary", token)).IsSuccess.ShouldBeTrue();
        (await platform.Get("operations", token)).IsSuccess.ShouldBeTrue();

        fixture.Limited.ShouldBeEmpty();
    }

    private static void Refused<T>(Result<T> result)
    {
        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldBe("'records' serves a purpose");
    }

    // A provider over three stored connections, one of which serves a purpose and one the platform's rows. Each build is recorded by name.
    private sealed class Fixture
    {
        public Fixture()
        {
            Configurations =
            [
                Configuration(PurposedId, "records"),
                Configuration(OrdinaryId, "ordinary"),
                Configuration(PlatformId, "operations"),
            ];

            var store = new Mock<IDomainConfigurationProvider<IConnectionImplementationConfiguration>>();
            store.Setup(s => s.Get(It.IsAny<string>(), ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string name, int _, ConfigurationReadOptions _, CancellationToken _) => Result<IConnectionImplementationConfiguration>.Succeeded(
                    Configurations.Single(c => string.Equals(c.Name, name, StringComparison.Ordinal))));
            store.Setup(s => s.Get(It.IsAny<Guid>(), ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid id, int _, ConfigurationReadOptions _, CancellationToken _) => Result<IConnectionImplementationConfiguration>.Succeeded(
                    Configurations.Single(c => c.Id == id)));
            store.Setup(s => s.Get(ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IReadOnlyList<IConnectionImplementationConfiguration>>.Succeeded(Configurations));

            var implementation = new Mock<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>>();
            implementation.Setup(i => i.Create(It.IsAny<IConnectionImplementationConfiguration>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IConnectionImplementationConfiguration configuration, CancellationToken _) =>
                {
                    Built.Add(configuration.Name);
                    var connection = new Mock<IDocumentConnection>();
                    connection.As<IDataConnection>();
                    connection.As<ISessionLimitedConnection>()
                        .Setup(c => c.KeepSessionsInOwnDatabase(It.IsAny<Func<CancellationToken, Task<Result<IReadOnlyList<IConnectionImplementationConfiguration>>>>>()))
                        .Callback(() => Limited.Add(configuration.Name));
                    return Result<IGenericConnection>.Succeeded(connection.Object);
                });

            Provider = new ConnectionProvider(States, new PurposeGateDouble().Serving("records").HoldingPlatformRows(PlatformId), NullLogger<ConnectionProvider>.Instance);
            Provider.Register(store.Object).IsSuccess.ShouldBeTrue();
            Provider.Register(Implementation, () => implementation.Object).IsSuccess.ShouldBeTrue();
        }

        public DisabledStatesDouble States { get; } = new();

        public ConnectionProvider Provider { get; }

        public List<IConnectionImplementationConfiguration> Configurations { get; }

        public List<string> Built { get; } = [];

        public List<string> Limited { get; } = [];

        private static IConnectionImplementationConfiguration Configuration(Guid id, string name)
        {
            var configuration = new Mock<IConnectionImplementationConfiguration>();
            configuration.SetupProperty(c => c.Id, id);
            configuration.SetupProperty(c => c.Name, name);
            configuration.SetupProperty(c => c.Implementation, Implementation);
            return configuration.Object;
        }
    }
}

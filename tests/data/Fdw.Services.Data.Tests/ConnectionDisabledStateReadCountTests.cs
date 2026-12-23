using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.TestDouble;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-3951: the state a command is admitted on is read from the store once for a caller and kept for a few seconds, through the configuration
/// gateway's cache, so a run of commands on one connection does not read it once a command. A disable on this host is seen by the next command,
/// a disable on another host within <see cref="ConnectionDisabledStates.StateKeptFor"/>, and a read that fails refuses and is never kept.
/// </summary>
[Trait("Category", "Caching")]
public sealed class ConnectionDisabledStateReadCountTests
{
    private const string Connection = "PlatformConfiguration";
    private static readonly Guid ConnectionId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid TenantId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TwentyCommandsOfOneCallerReadTheStateOnce()
    {
        var store = new CountingStore();
        var states = store.States(Caller(TenantId));

        for (var command = 0; command < 20; command++)
        {
            var state = await states.Read(ConnectionId, TestContext.Current.CancellationToken);
            state.IsSuccess.ShouldBeTrue(state.CurrentMessage);
            state.Value.ShouldBeNull();
        }

        store.StateReads.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task CommandsOverAMinuteReadTheStateNoMoreThanOnceInTheStatesOwnTime()
    {
        var store = new CountingStore();
        var states = store.States(Caller(TenantId));

        for (var second = 0; second < 60; second++)
        {
            (await states.Read(ConnectionId, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
            store.Clock.Advance(TimeSpan.FromSeconds(1));
        }

        var windows = (int)Math.Ceiling(60 / ConnectionDisabledStates.StateKeptFor.TotalSeconds);
        store.StateReads.ShouldBeLessThanOrEqualTo(windows + 1);
        store.StateReads.ShouldBeGreaterThan(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ADisableOnThisHostRefusesTheNextCommandAtOnce()
    {
        var store = new CountingStore();
        var states = store.States(Caller(TenantId));
        (await states.Read(ConnectionId, TestContext.Current.CancellationToken)).Value.ShouldBeNull();

        var disabled = await states.Disable(ConnectionId, TenantId, false, "three failed runs in a row", "threshold 'x' rule 1", TestContext.Current.CancellationToken);
        disabled.IsSuccess.ShouldBeTrue(disabled.CurrentMessage);

        var state = await states.Read(ConnectionId, TestContext.Current.CancellationToken);
        state.Value.ShouldNotBeNull().Reason.ShouldBe("three failed runs in a row");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnEnableOnThisHostLetsTheNextCommandThroughAtOnce()
    {
        var store = new CountingStore();
        store.Disable("three failed runs in a row");
        var states = store.States(Caller(TenantId));
        (await states.Read(ConnectionId, TestContext.Current.CancellationToken)).Value.ShouldNotBeNull();

        var enabled = await states.Enable(ConnectionId, "the query was fixed", TestContext.Current.CancellationToken);
        enabled.IsSuccess.ShouldBeTrue(enabled.CurrentMessage);

        (await states.Read(ConnectionId, TestContext.Current.CancellationToken)).Value.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ADisableOnAnotherHostRefusesACommandHereWithinTheStatesOwnTime()
    {
        var store = new CountingStore();
        var states = store.States(Caller(TenantId));
        (await states.Read(ConnectionId, TestContext.Current.CancellationToken)).Value.ShouldBeNull();

        store.Disable("disabled by the ETL host");
        store.Clock.Advance(ConnectionDisabledStates.StateKeptFor);

        var state = await states.Read(ConnectionId, TestContext.Current.CancellationToken);
        state.Value.ShouldNotBeNull().Reason.ShouldBe("disabled by the ETL host");
        ConnectionDisabledStates.StateKeptFor.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AReadThatFailsRefusesTheCommandAndIsNotKept()
    {
        var store = new CountingStore { Fails = true };
        var states = store.States(Caller(TenantId));

        (await states.Read(ConnectionId, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await states.Read(ConnectionId, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();

        store.StateReads.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStateThatCannotBeReadAgainOnceItsTimeIsOverRefusesAndIsNeverTakenAsEnabled()
    {
        var store = new CountingStore();
        var states = store.States(Caller(TenantId));
        (await states.Read(ConnectionId, TestContext.Current.CancellationToken)).Value.ShouldBeNull();

        store.Fails = true;
        store.Clock.Advance(ConnectionDisabledStates.StateKeptFor);

        (await states.Read(ConnectionId, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TwoCallersEachReadTheStateForThemselves()
    {
        var store = new CountingStore();

        (await store.States(Caller(TenantId)).Read(ConnectionId, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        (await store.States(Caller(Guid.NewGuid())).Read(ConnectionId, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        store.StateReads.ShouldBe(2);
    }

    private static IAuthenticationContext Caller(Guid tenantId)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.IsAuthenticated).Returns(true);
        caller.SetupGet(c => c.UserId).Returns(Guid.NewGuid().ToString());
        caller.SetupGet(c => c.ActiveTenantId).Returns(tenantId);
        return caller.Object;
    }

    // The configuration store as one host's gateway reaches it: the connection's own row, the current state row, and the reads of the state counted.
    // A disable written straight to the rows is one another host made: it drops nothing in this host's cache.
    private sealed class CountingStore : IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>
    {
        private readonly Mock<IDataConnection> _connection = new();
        private readonly DataGatewayResultCache _cache;
        private ConnectionDisabledConfiguration? _current;

        public CountingStore()
        {
            _cache = new DataGatewayResultCache(new MemoryCache(new MemoryCacheOptions { Clock = Clock }), loggerFactory: null);

            _connection
                .Setup(c => c.Execute<IEnumerable<ConnectionDisabledConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    StateReads++;
                    return Fails
                        ? GenericResult<IEnumerable<ConnectionDisabledConfiguration>>.Failure(new Fdw.Messages.GenericMessage("store down"))
                        : GenericResult<IEnumerable<ConnectionDisabledConfiguration>>.Success(_current is null ? [] : [_current]);
                });
            _connection
                .Setup(c => c.Execute<IEnumerable<ConnectionTenantConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(GenericResult<IEnumerable<ConnectionTenantConfiguration>>.Success([new ConnectionTenantConfiguration { Id = ConnectionId, TenantId = TenantId }]));
            _connection
                .Setup(c => c.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataCommand command, IDataContainer _, CancellationToken _) =>
                {
                    _current = ((ConfigurationSaveCommand<ConnectionDisabledConfiguration>)command).Data;
                    return GenericResult<ConfigurationWriteResult>.Success(new ConfigurationWriteResult([], new Dictionary<string, object?>()));
                });
        }

        public ManualClock Clock { get; } = new();

        public int StateReads { get; private set; }

        public bool Fails { get; set; }

        public void Disable(string reason)
            => _current = new ConnectionDisabledConfiguration
            {
                Id = Guid.NewGuid(),
                ConnectionId = ConnectionId,
                DisabledAt = DateTimeOffset.UtcNow,
                DisabledReason = reason,
                DisabledBy = "another host",
                TenantId = TenantId,
            };

        // The states of one caller of this host: every caller of the host shares the host's one gateway and its cache.
        public ConnectionDisabledStates States(IAuthenticationContext caller)
        {
            var accessor = new Mock<IAuthenticationContextAccessor>();
            accessor.SetupProperty(a => a.Current, caller);

            var gateway = new ConfigurationGateway(
                Connection,
                this,
                new ConfigurationSchema { Connections = [new MockConnectionConfiguration { Name = Connection, Implementation = MockConnectionType.OptionName }] },
                NullLogger<ConfigurationGateway>.Instance,
                _cache,
                new MainDataGatewayConfiguration { IsEnabled = true, EnableCache = true },
                accessor.Object,
                publisher: null,
                () => true,
                builtTree: [Tree()]);

            var gateways = new Mock<IConfigurationGatewayProvider>();
            gateways.Setup(p => p.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway));

            var policy = new Mock<ICrossTenantChangePolicy>();
            policy.Setup(p => p.Permit(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

            return new ConnectionDisabledStates(gateways.Object, Connection, accessor.Object, policy.Object, TimeProvider.System, NullLogger<ConnectionDisabledStates>.Instance);
        }

        public Task<IGenericResult<IGenericConnection>> Create(IConnectionImplementationConfiguration configuration, CancellationToken cancellationToken = default)
            => Task.FromResult<IGenericResult<IGenericConnection>>(GenericResult<IGenericConnection>.Success(_connection.Object));

        public Task<IGenericResult<Fdw.Abstractions.IGenericService>> Create(IImplementationConfiguration configuration, CancellationToken cancellationToken = default)
            => Task.FromResult<IGenericResult<Fdw.Abstractions.IGenericService>>(GenericResult<Fdw.Abstractions.IGenericService>.Success(_connection.Object));

        private static IDataStore Tree()
        {
            var path = new Mock<IDataNodePath>();
            var store = new Mock<IDataStore>();
            var containers = new[] { "ConnectionDisabled", "Connection" }.Select(name =>
            {
                var container = new Mock<IDataContainer>();
                container.SetupGet(c => c.Name).Returns(name);
                container.SetupGet(c => c.Parent).Returns(path.Object);
                path.Setup(p => p.Container(name)).Returns(GenericResult<IDataContainer>.Success(container.Object));
                return container.Object;
            }).ToList();

            path.SetupGet(p => p.Name).Returns("conn");
            path.SetupGet(p => p.Containers).Returns(containers);
            store.SetupGet(s => s.Name).Returns(Connection);
            store.SetupGet(s => s.Paths).Returns([path.Object]);
            store.Setup(s => s.Path("conn")).Returns(GenericResult<IDataNodePath>.Success(path.Object));
            return store.Object;
        }
    }

    private sealed class ManualClock : ISystemClock
    {
        public DateTimeOffset UtcNow { get; private set; } = new(2026, 12, 21, 21, 33, 22, TimeSpan.Zero);

        public void Advance(TimeSpan by) => UtcNow += by;
    }
}

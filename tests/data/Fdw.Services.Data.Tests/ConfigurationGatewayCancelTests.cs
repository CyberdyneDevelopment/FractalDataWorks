using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.TestDouble;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Configuration;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-7096: a cancel answered while the configuration gateway opens its connection or begins a transaction comes back from its public methods as
/// that cancel, not as ConnectionCreationFailed or BeginTransactionFailed (FDW-7031 passes them up with <c>Caused</c>).
/// </summary>
/// <remarks>
/// The schema declares the gateway's own connection as the test-owned <see cref="MockConnectionType"/>; the connection provider is a strict stand-in
/// that answers each test's cancel, so no store is reached.
/// </remarks>
public sealed class ConfigurationGatewayCancelTests
{
    private const string ConnectionName = "PlatformConfiguration";

    private static readonly DataStoreTarget Target = new(ConnectionName, "conn", "Connection");

    private static ConfigurationGateway Gateway(Result<IGenericConnection> created)
    {
        var connections = new Mock<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>>(MockBehavior.Strict);
        connections.Setup(p => p.Create(It.IsAny<IConnectionImplementationConfiguration>(), It.IsAny<CancellationToken>())).ReturnsAsync(created);
        var schema = new ConfigurationSchema
        {
            Connections = new List<IConnectionImplementationConfiguration>
            {
                new MockConnectionConfiguration { Name = ConnectionName, Implementation = MockConnectionType.OptionName },
            },
        };

        return new ConfigurationGateway(ConnectionName, connections.Object, schema);
    }

    private static IDataCommand Command() => new Mock<IDataCommand>(MockBehavior.Strict).Object;

    [Fact]
    public async Task AWriteWhoseConnectionBuildWasCancelledPassesTheCancelUp() =>
        Cancels.ShouldBeTheCancel(await Gateway(Cancels.Of<IGenericConnection>()).Execute(Command(), Target, TestContext.Current.CancellationToken));

    [Fact]
    public async Task AReadWhoseConnectionBuildWasCancelledPassesTheCancelUp() =>
        Cancels.ShouldBeTheCancel(
            (await Gateway(Cancels.Of<IGenericConnection>()).Execute<IEnumerable<object>>(Command(), Target, useCache: false, TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task ATransactionWhoseConnectionBuildWasCancelledPassesTheCancelUp() =>
        Cancels.ShouldBeTheCancel((await Gateway(Cancels.Of<IGenericConnection>()).BeginTransaction(ConnectionName, TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task ATransactionTheConnectionCancelledBeginningPassesTheCancelUpNotBeginTransactionFailed()
    {
        var connection = new Mock<ITransactionalDataConnection>(MockBehavior.Strict);
        connection.Setup(c => c.BeginTransaction(It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Of<IDataConnectionTransaction>());

        var result = await Gateway(Result<IGenericConnection>.Succeeded(connection.Object)).BeginTransaction(ConnectionName, TestContext.Current.CancellationToken);

        Cancels.ShouldBeTheCancel(result.WithoutValue());
        connection.VerifyAll();
    }
}

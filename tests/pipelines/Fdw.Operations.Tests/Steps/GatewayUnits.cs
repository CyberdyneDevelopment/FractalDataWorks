using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Moq;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The transactions of a mocked gateway for the steps that keep the tracker's writes as the gateway's own: each write in a transaction is the gateway's write,
/// and the commit succeeds. Why: a change of an item read by its Id is one transaction (as a held item's), and these steps judge what was written, not how.
/// </summary>
internal static class GatewayUnits
{
    /// <summary>Has every transaction the tracker begins on the gateway write through the gateway's own write.</summary>
    /// <param name="gateway">The mocked gateway; its write is set up by the steps.</param>
    public static void WritesThroughUnits(this Mock<IDataGateway> gateway)
        => gateway
            .Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                var unit = new Mock<IDataGatewayTransaction>(MockBehavior.Strict);
                unit
                    .Setup(u => u.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                    .Returns((IDataCommand command, DataStoreTarget target, CancellationToken token) => gateway.Object.Execute<int>(command, target, token));
                unit.Setup(u => u.Commit(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
                unit.Setup(u => u.DisposeAsync()).Returns(ValueTask.CompletedTask);
                return GenericResult<IDataGatewayTransaction>.Success(unit.Object);
            });
}

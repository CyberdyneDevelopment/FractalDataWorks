using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// FDW-7144: a cancelled read in the create and delete existence checks is answered as the cancel (HTTP 499): a delete is not a 404 and a create does not go ahead.
/// </summary>
public sealed class ConnectionExistsCheckCancelTests
{
    private sealed class CreateProbe(IConnectionConfigurationProvider configurations)
        : CreateConnectionEndpointBase(NullLogger<CreateConnectionEndpointBase>.Instance, configurations);

    private sealed class DeleteProbe(IConnectionConfigurationProvider configurations, IConnectionProvider connections)
        : DeleteConnectionEndpointBase(configurations, connections, NullLogger<DeleteConnectionEndpointBase>.Instance);

    private static Mock<IConnectionConfigurationProvider> CancelledRead()
    {
        var configurations = new Mock<IConnectionConfigurationProvider>(MockBehavior.Strict);
        configurations.Setup(c => c.Get("files", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IConnectionImplementationConfiguration>());
        return configurations;
    }

    [Fact]
    public async Task CreatingAConnectionWhoseExistenceReadWasCancelledAnswers499AndCreatesNothing()
    {
        var endpoint = Factory.Create<CreateProbe>(CancelledRead().Object);

        await endpoint.HandleAsync(new CreateConnectionRequest { Name = "files" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledResult.HttpStatus);
    }

    [Fact]
    public async Task DeletingAConnectionWhoseExistenceReadWasCancelledAnswers499NotNotFound()
    {
        var endpoint = Factory.Create<DeleteProbe>(CancelledRead().Object, new Mock<IConnectionProvider>(MockBehavior.Strict).Object);

        await endpoint.HandleAsync(new ConnectionNameRequest { Name = "files" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledResult.HttpStatus);
    }
}

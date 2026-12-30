using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// FDW-7025: a connection test its caller cancelled is answered as that cancel (HTTP 499), not as a 200 whose body says the test failed.
/// </summary>
public sealed class TestConnectionEndpointCancelTests
{
    private sealed class Probe(IAdministeredConnectionProvider connections, IConnectionConfigurationProvider configurations, IConnectionHealthRecords health)
        : TestConnectionEndpointBase(connections, configurations, health, Mock.Of<IAuthenticationContextAccessor>(), NullLogger<TestConnectionEndpointBase>.Instance);

    private static Mock<IConnectionConfigurationProvider> Configurations()
    {
        var configurations = new Mock<IConnectionConfigurationProvider>();
        configurations
            .Setup(c => c.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("no row")));
        return configurations;
    }

    [Fact]
    public async Task ACancelledLookupOfTheConnectionIsAnswered499()
    {
        var connections = new Mock<IAdministeredConnectionProvider>();
        connections
            .Setup(c => c.Get("files", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IGenericConnection>());
        var endpoint = Factory.Create<Probe>(connections.Object, Configurations().Object, new Mock<IConnectionHealthRecords>().Object);

        await endpoint.HandleAsync(new TestConnectionRequest { Name = "files" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledResult.HttpStatus);
    }

    [Fact]
    public async Task ACancelledTestOfTheConnectionIsAnswered499()
    {
        var connection = new Mock<IGenericConnection>();
        connection.Setup(c => c.TestConnection(It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult());
        var connections = new Mock<IAdministeredConnectionProvider>();
        connections.Setup(c => c.Get("files", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IGenericConnection>.Succeeded(connection.Object));
        var endpoint = Factory.Create<Probe>(connections.Object, Configurations().Object, new Mock<IConnectionHealthRecords>().Object);

        await endpoint.HandleAsync(new TestConnectionRequest { Name = "files" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledResult.HttpStatus);
    }
}

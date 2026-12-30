using Fdw.Services.Outbound;
using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Endpoints;
using Fdw.Services.Connections.TestDouble;
using Fdw.Services.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// FDW-7096: a test of an unsaved connection configuration that its caller cancelled is answered as that cancel (HTTP 499), not as a 200 or a
/// failed test. FDW-7025 made the endpoint take its status from the result; this proves it for a cancel at the build and at the probe.
/// </summary>
/// <remarks>
/// The request names the test-owned <see cref="MockConnectionType"/>, which states no defaults, no credentials and no host identity, so the
/// endpoint's own checks pass and the cancel comes from the connection provider or the connection.
/// </remarks>
public sealed class TestConnectionConfigEndpointCancelTests
{
    private sealed class Probe(IAdministeredConnectionProvider connections)
        : TestConnectionConfigEndpointBase(NullLogger<TestConnectionConfigEndpointBase>.Instance, connections)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    // The services the endpoint resolves: the settings, which a body with nothing to fill never reads, the role check, which answers "not a platform administrator",
    // and the outbound address policy (FDW-9244), which a connection that calls no address never asks.
    private static Action<DefaultHttpContext> Services()
        => ctx =>
        {
            var roles = new Mock<ISystemRoleConfiguration>(MockBehavior.Strict);
            roles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(false);
            var settings = new Lazy<IEffectiveSettingsProvider>(() => new Mock<IEffectiveSettingsProvider>(MockBehavior.Strict).Object);
            ctx.AddTestServices(s =>
            {
                s.AddSingleton(roles.Object);
                s.AddSingleton(settings);
                s.AddSingleton(new Mock<IOutboundAddressPolicy>(MockBehavior.Strict).Object);
            });
        };

    private static CreateConnectionRequest Request() => new() { Name = "files", ServiceType = MockConnectionType.OptionName };

    [Fact]
    public async Task ACancelledBuildOfTheConnectionIsAnswered499()
    {
        var connections = new Mock<IAdministeredConnectionProvider>(MockBehavior.Strict);
        connections.Setup(c => c.Get(It.IsAny<IGenericConfiguration>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Of<IGenericConnection>());
        var endpoint = Factory.Create<Probe>(Services(), connections.Object);

        await endpoint.HandleAsync(Request(), CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledResult.HttpStatus);
        connections.VerifyAll();
    }

    [Fact]
    public async Task ACancelledProbeOfTheConnectionIsAnswered499()
    {
        var connection = new Mock<IGenericConnection>(MockBehavior.Strict);
        connection.Setup(c => c.TestConnection(It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Plain());
        connection.Setup(c => c.Dispose());
        var connections = new Mock<IAdministeredConnectionProvider>(MockBehavior.Strict);
        connections.Setup(c => c.Get(It.IsAny<IGenericConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IGenericConnection>.Succeeded(connection.Object));
        var endpoint = Factory.Create<Probe>(Services(), connections.Object);

        await endpoint.HandleAsync(Request(), CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledResult.HttpStatus);
        connection.Verify(c => c.TestConnection(It.IsAny<CancellationToken>()), Times.Once);
    }
}

using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Identity.Abstractions;
using Fdw.Services.Outbound;
using Fdw.Services.Results;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Identity.Tests;

/// <summary>
/// FDW-9226: the client both identity kinds ask for a token with sends only to an address the platform administrator allows.
/// </summary>
public sealed class IdentityHttpClientAddressTests
{
    private const string TokenAddress = "https://login.example.dev/application/o/token/";

    private static (HttpClient Client, Mock<IOutboundAddressPolicy> Policy) NamedClient()
    {
        var policy = new Mock<IOutboundAddressPolicy>(MockBehavior.Strict);
        policy
            .Setup(p => p.Check(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Uri address, CancellationToken _) => GenericResult.Failure(
                ServicesResultCodes.ByName("OutboundAddressNotAllowed"),
                ResultDetails.Create("address", address.ToString(), "setting", "AllowedOutboundAddresses")));

        var services = new ServiceCollection();
        services.AddSingleton(policy.Object);
        IdentityHttpClient.Register(services);
        var client = services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>().CreateClient(IdentityHttpClient.Name);
        return (client, policy);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATokenRequestToAnAddressTheAdministratorDoesNotAllowIsNotSent()
    {
        var (client, policy) = NamedClient();

        var result = await new OAuth2TokenEndpointClient(client).Exchange(
            "partner", TokenAddress, "https://login.example.dev/application/o/etl/",
            new IdentityTokenRequest("api://partner", ["read"]),
            new Dictionary<string, string>(StringComparer.Ordinal) { ["client_id"] = "cid", ["client_secret"] = "shh" },
            TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        policy.Verify(p => p.Check(new Uri(TokenAddress), It.IsAny<CancellationToken>()), Times.Once);
    }
}

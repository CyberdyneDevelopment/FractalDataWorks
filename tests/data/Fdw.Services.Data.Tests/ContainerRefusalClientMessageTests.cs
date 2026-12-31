using Fdw.Messages;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>The client text of a refused read does not hold the container's name.</summary>
public class ContainerRefusalClientMessageTests
{
    private const string Container = "ClosedContainer";

    [Fact]
    public void A_missing_permission_does_not_tell_the_container()
    {
        var message = DataGatewayLogger<ContainerRefusalClientMessageTests>.ContainerAccessDenied(
            NullLogger<ContainerRefusalClientMessageTests>.Instance, Container, "data:closed");

        var text = message.ShouldBeAssignableTo<IClientMessage>()!.ClientText;
        text.ShouldNotBeNullOrWhiteSpace();
        text.ShouldNotContain(Container);
    }

    [Fact]
    public void A_denying_path_policy_does_not_tell_the_container()
    {
        var message = ContainerReadLog<ContainerRefusalClientMessageTests>.PathPolicyDenied(
            NullLogger<ContainerRefusalClientMessageTests>.Instance, "user", Container, "path", "policy", "reason");

        var text = message.ShouldBeAssignableTo<IClientMessage>()!.ClientText;
        text.ShouldNotBeNullOrWhiteSpace();
        text.ShouldNotContain(Container);
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Security.Encryption;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Context;
using Fdw.Services.Authentication.Abstractions.Execution;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Execution;
using Fdw.Services.Authentication.Flow;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Flow;

/// <summary>
/// FDW-10742: an update that broke is not a resume token or an authorization code that cannot be used.
/// </summary>
public sealed class StateStoreUpdateFailureTests
{
    private static IConfigurationGatewayProvider Gateways(Result<int> updated)
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.DataStores).Returns(Array.Empty<Fdw.Data.Abstractions.IDataStore>());
        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>())).ReturnsAsync(updated);
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        return gateways.Object;
    }

    private static Result<int> StoreDown() => Failure.From(new GenericMessage("the store is down"));

    private static DatabaseExecutionStore Executions(Result<int> updated) => new(
        Gateways(updated),
        new AuthenticationContextAccessor(),
        new Mock<IEncryptionCommandExecutor>(MockBehavior.Strict).Object,
        new Mock<IAuthenticationFlowProvider>(MockBehavior.Strict).Object,
        NullLogger<DatabaseExecutionStore>.Instance);

    private static DatabaseAuthorizationCodeStore Codes(Result<int> updated) => new(
        Gateways(updated),
        new AuthenticationContextAccessor(),
        new Mock<IEncryptionCommandExecutor>(MockBehavior.Strict).Object,
        new Mock<IAuthenticationFlowProvider>(MockBehavior.Strict).Object,
        NullLogger<DatabaseAuthorizationCodeStore>.Instance);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AResumeTokenWhoseUpdateBrokeKeepsTheStoresFailure()
    {
        var result = await Executions(StoreDown()).TryConsume("resume-token", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("the store is down");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAuthorizationCodeWhoseUpdateBrokeKeepsTheStoresFailure()
    {
        var result = await Codes(StoreDown()).Redeem("code", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("the store is down");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnUpdateThatMatchedNoRowStillRefusesTheTokenAndTheCode()
    {
        var token = await Executions(Result<int>.Succeeded(0)).TryConsume("resume-token", TestContext.Current.CancellationToken);
        var code = await Codes(Result<int>.Succeeded(0)).Redeem("code", TestContext.Current.CancellationToken);

        token.IsFailure.ShouldBeTrue();
        token.CurrentMessage.ShouldNotBeNull().ShouldNotContain("the store is down");
        code.IsFailure.ShouldBeTrue();
        code.CurrentMessage.ShouldNotBeNull().ShouldNotContain("the store is down");
    }
}

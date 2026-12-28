using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Security.Encryption;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Execution;
using Fdw.Services.Data.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Execution;

/// <summary>
/// A sign-in code and a resume token are used up by an update (FDW-10956). An update that fails answers with its own failure; an update that changes no
/// row answers as a code or a token that cannot be used.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Security")]
public sealed class SingleUseUpdateFailureTests
{
    private const string StoreDown = "TEST-81010";

    private static readonly IGenericResult<int> Failed =
        GenericResult<int>.Failure(new GenericMessage(MessageSeverity.Error, "the store is down", StoreDown, "Test"));

    private static IConfigurationGatewayProvider Gateways(IGenericResult<int> updated)
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>())).ReturnsAsync(updated);
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        return gateways.Object;
    }

    private static DatabaseAuthorizationCodeStore Codes(IGenericResult<int> updated)
        => new(Gateways(updated), new AuthenticationContextAccessor(), Mock.Of<IEncryptionCommandExecutor>(), Mock.Of<IAuthenticationFlowProvider>());

    private static DatabaseExecutionStore Executions(IGenericResult<int> updated)
        => new(Gateways(updated), new AuthenticationContextAccessor(), Mock.Of<IEncryptionCommandExecutor>(), Mock.Of<IAuthenticationFlowProvider>());

    [Fact]
    public async Task ACodeWhoseUpdateFailsAnswersTheStoresFailure()
    {
        var redeemed = await Codes(Failed).Redeem("a-code", TestContext.Current.CancellationToken);

        redeemed.IsFailure.ShouldBeTrue();
        redeemed.Messages.ShouldHaveSingleItem().Code.ShouldBe(StoreDown);
    }

    [Fact]
    public async Task ACodeThatChangesNoRowCannotBeRedeemed()
    {
        var redeemed = await Codes(GenericResult<int>.Success(0)).Redeem("a-code", TestContext.Current.CancellationToken);

        redeemed.IsFailure.ShouldBeTrue();
        redeemed.CurrentMessage.ShouldNotBeNull().ShouldContain("No sign-in code can be redeemed");
    }

    [Fact]
    public async Task ATokenWhoseUpdateFailsAnswersTheStoresFailure()
    {
        var consumed = await Executions(Failed).TryConsume("a-token", TestContext.Current.CancellationToken);

        consumed.IsFailure.ShouldBeTrue();
        consumed.Messages.ShouldHaveSingleItem().Code.ShouldBe(StoreDown);
    }

    [Fact]
    public async Task ATokenThatChangesNoRowCannotBeResumed()
    {
        var consumed = await Executions(GenericResult<int>.Success(0)).TryConsume("a-token", TestContext.Current.CancellationToken);

        consumed.IsFailure.ShouldBeTrue();
        consumed.CurrentMessage.ShouldNotBeNull().ShouldContain("No suspended flow can be resumed");
    }
}

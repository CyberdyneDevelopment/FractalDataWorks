using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Endpoints;
using Fdw.Services.Connections.Results;
using Fdw.Services.Outbound;
using Fdw.Services.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// FDW-9221: a connection that calls an address a caller stated is saved or tested only when the platform administrator's list allows every address
/// it would call. The connection's type states the addresses; a type that cannot is a refusal, never "none"; a type that calls none is asked of nothing.
/// </summary>
public sealed class OutboundAddressGateTests
{
    private static readonly Uri Espn = new("https://site.api.espn.com/apis/site/v2/");
    private static readonly Uri Metadata = new("http://169.254.169.254/latest/meta-data/");

    private static (Mock<IConnectionType> Type, IConnectionImplementationConfiguration Connection) Calling(IGenericResult<IReadOnlyList<Uri>> answer)
    {
        var connection = new Mock<IConnectionImplementationConfiguration>();
        connection.SetupGet(c => c.Name).Returns("Scores");
        var type = new Mock<IConnectionType>();
        type.SetupGet(t => t.Name).Returns("Http");
        type.Setup(t => t.AddressesCalled(connection.Object, It.IsAny<ILogger>())).Returns(answer);
        return (type, connection.Object);
    }

    private static IGenericResult<IReadOnlyList<Uri>> Addresses(params Uri[] addresses)
        => GenericResult<IReadOnlyList<Uri>>.Success(addresses);

    private static Mock<IOutboundAddressPolicy> Policy(params Uri[] allowed)
    {
        var policy = new Mock<IOutboundAddressPolicy>(MockBehavior.Strict);
        policy
            .Setup(p => p.Check(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Uri address, CancellationToken _) => Array.IndexOf(allowed, address) >= 0
                ? GenericResult.Success()
                : GenericResult.Failure(
                    ServicesResultCodes.ByName("OutboundAddressNotAllowed"),
                    ResultDetails.Create("address", address.ToString(), "setting", "AllowedOutboundAddresses")));
        return policy;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Connections.FDW9221")]
    public async Task AConnectionWhoseAddressIsAllowedIsAdmitted()
    {
        var (type, connection) = Calling(Addresses(Espn));

        var result = await OutboundAddressGate.Admit(type.Object, connection, Policy(Espn).Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Connections.FDW9221")]
    public async Task AConnectionWhoseAddressIsNotAllowedIsRefusedWithTheCodeForIt()
    {
        var (type, connection) = Calling(Addresses(Metadata));

        var result = await OutboundAddressGate.Admit(type.Object, connection, Policy(Espn).Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeSameAs(ServicesResultCodes.ByName("OutboundAddressNotAllowed"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Connections.FDW9221")]
    public async Task EveryAddressTheConnectionWouldCallMustBeAllowed()
    {
        var (type, connection) = Calling(Addresses(Espn, Metadata));

        var result = await OutboundAddressGate.Admit(type.Object, connection, Policy(Espn).Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Connections.FDW9221")]
    public async Task AConnectionThatCallsNoAddressIsAdmittedWithoutAskingTheList()
    {
        var (type, connection) = Calling(Addresses());
        var policy = new Mock<IOutboundAddressPolicy>(MockBehavior.Strict);

        var result = await OutboundAddressGate.Admit(type.Object, connection, policy.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Connections.FDW9221")]
    public async Task AConnectionTypeThatCannotSayWhichAddressItCallsIsARefusalAndTheListIsNotAsked()
    {
        var undetermined = GenericResult<IReadOnlyList<Uri>>.Failure(
            ConnectionsResultCodes.ByName("CalledAddressesUndetermined"),
            ResultDetails.Create("name", "Scores", "reason", "its base address is not an absolute http or https address"));
        var (type, connection) = Calling(undetermined);
        var policy = new Mock<IOutboundAddressPolicy>(MockBehavior.Strict);

        var result = await OutboundAddressGate.Admit(type.Object, connection, policy.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeSameAs(ConnectionsResultCodes.ByName("CalledAddressesUndetermined"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Connections.FDW9221")]
    public async Task AListThatCannotBeReadRefusesTheConnection()
    {
        var (type, connection) = Calling(Addresses(Espn));
        var policy = new Mock<IOutboundAddressPolicy>(MockBehavior.Strict);
        policy
            .Setup(p => p.Check(Espn, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(new Fdw.Messages.GenericMessage("the store is down")));

        var result = await OutboundAddressGate.Admit(type.Object, connection, policy.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Connections.FDW9221")]
    public void TheRefusalIsA400WhoseDetailStatesTheAddressAndWhoAllowsIt()
    {
        var result = GenericResult.Failure(
            ServicesResultCodes.ByName("OutboundAddressNotAllowed"),
            ResultDetails.Create("address", "http://169.254.169.254:80", "setting", "AllowedOutboundAddresses"));

        var (status, response) = ResultHttpStatusMapper.Map(result, new DefaultHttpContext());

        status.ShouldBe(400);
        response.Detail.ShouldNotBeNull().ShouldContain("http://169.254.169.254:80");
        response.Detail.ShouldContain("platform administrator");
    }
}

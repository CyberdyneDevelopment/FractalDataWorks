using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.TokenManagers;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.TokenManagers;

/// <summary>
/// FDW-6830: a revocation read or write that was cancelled is not CheckFailed or RevokeFailed; the caller gets the cancel whole.
/// </summary>
public sealed class TokenRevocationStoreCancelTests
{
    private static TokenRevocationStore Store(Mock<IConfigurationGateway> gateway)
    {
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        return new TokenRevocationStore(gateways.Object, Mock.Of<IAuthenticationContextAccessor>());
    }

    [Fact]
    public async Task ACancelledRevocationCheckPassesUpAsCancelled()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<RevokedAccessTokenEntry>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IEnumerable<RevokedAccessTokenEntry>>());

        var checkedToken = await Store(gateway).IsRevoked(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);

        checkedToken.IsFailure.ShouldBeFalse();
        checkedToken.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task ACancelledRevocationWritePassesUpAsCancelled()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<int>());

        var revoked = await Store(gateway).RevokeAll(Guid.NewGuid(), DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);

        revoked.IsFailure.ShouldBeFalse();
        revoked.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }
}

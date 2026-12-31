using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Multitenancy.Endpoints.Tests;

/// <summary>
/// FDW-7125: a cancelled read of an organization's rows (RetentionStore.Rows, reached through the legal holds) reaches the caller as
/// cancelled, never as ReadFailed, and a hold is not written after it. The gateway stand-in is strict.
/// </summary>
public sealed class LegalHoldsCancelTests
{
    private static readonly Guid Finance = new("44444444-0000-0000-0000-000000000001");
    private static readonly RetentionTables Tables = new("PlatformConfiguration", "tenant", "RetentionPolicy", "LegalHold");

    private static (LegalHolds Service, Mock<IConfigurationGateway> Gateway) Create()
    {
        var gateway = new Mock<IConfigurationGateway>(MockBehavior.Strict);
        gateway.Setup(g => g.Execute<IEnumerable<LegalHoldRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IEnumerable<LegalHoldRow>>());
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(g => g.Get("PlatformConfiguration")).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        return (new LegalHolds(gateways.Object, Tables, RetentionTestScope.Scope(true).Object, NullLogger<LegalHolds>.Instance), gateway);
    }

    [Fact]
    public async Task ACancelledReadOfTheHoldsPassesUpAsCancelled()
    {
        var (service, _) = Create();

        var listed = await service.List(Finance, false, TestContext.Current.CancellationToken);

        listed.IsFailure.ShouldBeFalse();
        listed.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task ACancelledReadWhenPlacingAHoldPassesUpAsCancelledAndNothingIsWritten()
    {
        var (service, gateway) = Create();

        var placed = await service.Place(Finance, "contracts/acme.pdf", "Litigation", "user-1", TestContext.Current.CancellationToken);

        placed.IsFailure.ShouldBeFalse();
        placed.ResultCode().ShouldBe(CancelledResult.ResultCode);
        gateway.Verify(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}

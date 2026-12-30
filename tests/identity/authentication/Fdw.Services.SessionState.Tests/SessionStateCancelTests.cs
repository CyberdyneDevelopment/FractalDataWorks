using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.SessionState;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.SessionState.Tests;

/// <summary>
/// FDW-6830: a session-state read or write that was cancelled reaches the caller as a cancel (Status.IsFailure false, result code 10010),
/// never as GetStateFailed, SaveStateFailed or the like. The provider hands the store's cancel up, and the service hands the provider's up.
/// </summary>
public sealed class SessionStateCancelTests
{
    private static readonly string User = Guid.NewGuid().ToString();

    private static Result Cancelled() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();

    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static void ShouldBeCancelled(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    // ----- SessionStateConfigurationProvider: the store answers a cancel -----

    private static SessionStateConfigurationProvider ProviderOver(Mock<IConfigurationGateway> gateway)
    {
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        return new SessionStateConfigurationProvider(gateways.Object, NullLogger<SessionStateConfigurationProvider>.Instance);
    }

    private static Mock<IConfigurationGateway> GatewayAnswering<T>(Result<T> answer)
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.DataStores).Returns(Array.Empty<Fdw.Data.Abstractions.IDataStore>());
        gateway.Setup(g => g.Execute<T>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        return gateway;
    }

    [Fact]
    public async Task AGetRecordWhoseStoreReadWasCancelledPassesTheCancelUp()
    {
        var provider = ProviderOver(GatewayAnswering(Cancelled<IEnumerable<SessionStateRecord>>()));

        var result = await provider.GetRecord(Guid.NewGuid(), "ui:filter", TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task AGetAllRecordsWhoseStoreReadWasCancelledPassesTheCancelUp()
    {
        var provider = ProviderOver(GatewayAnswering(Cancelled<IEnumerable<SessionStateRecord>>()));

        var result = await provider.GetAllRecords(Guid.NewGuid(), TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task AnInsertWhoseStoreWriteWasCancelledPassesTheCancelUp()
    {
        var provider = ProviderOver(GatewayAnswering(Cancelled<int>()));

        var result = await provider.Insert(
            new SessionStateRecord { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), StateKey = "ui:filter", StateValue = "{}" },
            TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }

    // ----- SessionStateService: the provider answers a cancel -----

    private static Mock<SessionStateConfigurationProvider> StrictProvider()
        => new(MockBehavior.Strict, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object, NullLogger<SessionStateConfigurationProvider>.Instance);

    private static SessionStateService ServiceOver(Mock<SessionStateConfigurationProvider> provider)
        => new(provider.Object, NullLogger<SessionStateService>.Instance);

    [Fact]
    public async Task SavingStateWhoseExistingRecordReadWasCancelledPassesTheCancelUp()
    {
        var provider = StrictProvider();
        provider.Setup(p => p.GetRecord(It.IsAny<Guid>(), "ui:filter", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<SessionStateRecord?>());

        var result = await ServiceOver(provider).SaveState(User, "ui:filter", "value", TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task SavingStateWhoseInsertWasCancelledPassesTheCancelUp()
    {
        var provider = StrictProvider();
        provider.Setup(p => p.GetRecord(It.IsAny<Guid>(), "ui:filter", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SessionStateRecord?>.NoValue());
        provider.Setup(p => p.Insert(It.IsAny<SessionStateRecord>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());

        var result = await ServiceOver(provider).SaveState(User, "ui:filter", "value", TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task GettingStateWhoseRecordReadWasCancelledPassesTheCancelUp()
    {
        var provider = StrictProvider();
        provider.Setup(p => p.GetRecord(It.IsAny<Guid>(), "ui:filter", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<SessionStateRecord?>());

        var result = await ServiceOver(provider).GetState<string>(User, "ui:filter", TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task DeletingStateWhoseDeleteWasCancelledPassesTheCancelUp()
    {
        var provider = StrictProvider();
        provider.Setup(p => p.Delete(It.IsAny<Guid>(), "ui:filter", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());

        var result = await ServiceOver(provider).DeleteState(User, "ui:filter", TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task ListingStateKeysWhoseReadWasCancelledPassesTheCancelUp()
    {
        var provider = StrictProvider();
        provider.Setup(p => p.GetAllRecords(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<IReadOnlyList<SessionStateRecord>>());

        var result = await ServiceOver(provider).GetAllKeys(User, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task ClearingAllStateWhoseDeleteWasCancelledPassesTheCancelUp()
    {
        var provider = StrictProvider();
        provider.Setup(p => p.DeleteAll(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());

        var result = await ServiceOver(provider).ClearAll(User, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Messages;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.SessionState;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Tests.Shared;

namespace Fdw.Services.SessionState.Tests;

/// <summary>
/// Unit tests for <see cref="SessionStateConfigurationProvider"/>.
///
/// Only <see cref="IConfigurationGateway"/> is faked. The real provider runs under test.
/// </summary>
[Trait("Priority", "P1")]
public class SessionStateConfigurationProviderTests
{
    // The provider selects its own gateway now, so the fake is handed to it through a gateway
    // provider rather than directly. Everything below still exercises the real provider against a
    // faked gateway; only how it gets one changed.
    private static SessionStateConfigurationProvider MakeProvider(Mock<IConfigurationGateway> gateway)
    {
        var gatewayProvider = new Mock<IConfigurationGatewayProvider>();
        gatewayProvider
            .Setup(p => p.Get(It.IsAny<string>()))
            .Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));

        return new SessionStateConfigurationProvider(
            gatewayProvider.Object,
            NullLogger<SessionStateConfigurationProvider>.Instance);
    }

    // ── GetRecord ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetRecord_WhenRowExists_ReturnsRecord()
    {
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        GatewayWriteTransaction.StubOn(gateway);
        gateway.Setup(g => g.DataStores).Returns((System.Collections.Generic.IReadOnlyList<Fdw.Data.Abstractions.IDataStore>)System.Array.Empty<Fdw.Data.Abstractions.IDataStore>());
        var expectedRecord = new SessionStateRecord { Id = Guid.NewGuid(), UserId = userId, StateKey = "ui:dashboard:filter" };

        gateway.Setup(g => g.Execute<IEnumerable<SessionStateRecord>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<SessionStateRecord>>.Succeeded([expectedRecord]));

        var provider = MakeProvider(gateway);

        var result = await provider.GetRecord(userId, "ui:dashboard:filter", TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldNotBeNull();
        resultValue.StateKey.ShouldBe("ui:dashboard:filter");
    }

    [Fact]
    public async Task GetRecord_WhenNoRow_ReturnsSuccessWithNull()
    {
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        GatewayWriteTransaction.StubOn(gateway);
        gateway.Setup(g => g.DataStores).Returns((System.Collections.Generic.IReadOnlyList<Fdw.Data.Abstractions.IDataStore>)System.Array.Empty<Fdw.Data.Abstractions.IDataStore>());

        gateway.Setup(g => g.Execute<IEnumerable<SessionStateRecord>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<SessionStateRecord>>.Succeeded([]));

        var provider = MakeProvider(gateway);

        var result = await provider.GetRecord(userId, "nonexistent", TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBeNull();
    }

    [Fact]
    public async Task GetRecord_WhenGatewayFails_ReturnsFailure()
    {
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        GatewayWriteTransaction.StubOn(gateway);
        gateway.Setup(g => g.DataStores).Returns((System.Collections.Generic.IReadOnlyList<Fdw.Data.Abstractions.IDataStore>)System.Array.Empty<Fdw.Data.Abstractions.IDataStore>());

        gateway.Setup(g => g.Execute<IEnumerable<SessionStateRecord>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "DB error", "TEST-71000", "Test")));

        var provider = MakeProvider(gateway);

        var result = await provider.GetRecord(userId, "any", TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.ResultCode().ShouldBe(71000);
    }

    [Fact]
    public async Task AReadThatFailsKeepsTheStoresCodeFirst()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<SessionStateRecord>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "the store is down", "TEST-81010", "Test")));

        var result = await MakeProvider(gateway).GetRecord(Guid.NewGuid(), "any", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages[0].Code.ShouldBe("TEST-81010");
        result.Messages.Count.ShouldBe(2);
    }

    // ── GetAllRecords ─────────────────────────────────────────────────────────

    [Fact]
    public async Task GetAllRecords_ReturnsAllUserRecords()
    {
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        GatewayWriteTransaction.StubOn(gateway);
        gateway.Setup(g => g.DataStores).Returns((System.Collections.Generic.IReadOnlyList<Fdw.Data.Abstractions.IDataStore>)System.Array.Empty<Fdw.Data.Abstractions.IDataStore>());

        gateway.Setup(g => g.Execute<IEnumerable<SessionStateRecord>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<SessionStateRecord>>.Succeeded([
                new SessionStateRecord { UserId = userId, StateKey = "k1" },
                new SessionStateRecord { UserId = userId, StateKey = "k2" }
            ]));

        var provider = MakeProvider(gateway);

        var result = await provider.GetAllRecords(userId, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldNotBeNull();
        resultValue.Count.ShouldBe(2);
    }

    // ── Insert ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Insert_WhenGatewaySucceeds_ReturnsSuccess()
    {
        var gateway = new Mock<IConfigurationGateway>();
        GatewayWriteTransaction.StubOn(gateway);
        gateway.Setup(g => g.DataStores).Returns((System.Collections.Generic.IReadOnlyList<Fdw.Data.Abstractions.IDataStore>)System.Array.Empty<Fdw.Data.Abstractions.IDataStore>());

        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.Succeeded(1));

        var provider = MakeProvider(gateway);
        var record = new SessionStateRecord { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), StateKey = "k", StateValue = "v" };

        var result = await provider.Insert(record, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    // ── Delete ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Delete_WhenGatewaySucceeds_ReturnsSuccess()
    {
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        GatewayWriteTransaction.StubOn(gateway);
        gateway.Setup(g => g.DataStores).Returns((System.Collections.Generic.IReadOnlyList<Fdw.Data.Abstractions.IDataStore>)System.Array.Empty<Fdw.Data.Abstractions.IDataStore>());

        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.Succeeded(1));

        var provider = MakeProvider(gateway);

        var result = await provider.Delete(userId, "k", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    // ── DeleteAll ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task DeleteAll_WhenGatewayFails_ReturnsFailure()
    {
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        GatewayWriteTransaction.StubOn(gateway);
        gateway.Setup(g => g.DataStores).Returns((System.Collections.Generic.IReadOnlyList<Fdw.Data.Abstractions.IDataStore>)System.Array.Empty<Fdw.Data.Abstractions.IDataStore>());

        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("Delete failed")));

        var provider = MakeProvider(gateway);

        var result = await provider.DeleteAll(userId, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task AGatewayThatIsRefusedIsThrownWithTheReason()
    {
        var gatewayProvider = new Mock<IConfigurationGatewayProvider>();
        gatewayProvider
            .Setup(p => p.Get(It.IsAny<string>()))
            .Returns(Failure.From(new GenericMessage("the gateway is not registered")));
        var provider = new SessionStateConfigurationProvider(gatewayProvider.Object, NullLogger<SessionStateConfigurationProvider>.Instance);

        var thrown = await Should.ThrowAsync<InvalidOperationException>(
            () => provider.DeleteAll(Guid.NewGuid(), TestContext.Current.CancellationToken));

        thrown.Message.ShouldContain("the gateway is not registered");
    }
}

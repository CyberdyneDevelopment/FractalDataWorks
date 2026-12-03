using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Data;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Tests.Shared;

namespace Fdw.Operations.Tests.Execution;

/// <summary>
/// FDW-8698: with ops.ExecutionItem's TenantId typed Metadata and its ResultMessage typed Descriptive, a plain read returns the item with both at their
/// defaults. A state change, or the end of a run, then wrote the whole item back and set the tenant to the empty id and the message to nothing. The
/// tracker's updates now state the fields they change, so neither field is ever in one of them.
/// </summary>
public sealed class ExecutionTrackingServiceStatedFieldsTests
{
    private sealed class StubGatewayProvider(IDataGateway gateway) : IDataGatewayProvider
    {
        public IDataGateway ByName(string name) => gateway;
    }

    private readonly Mock<IDataGateway> _gateway = new();
    private readonly List<UpdateCommand<ExecutionItem>> _updates = [];
    private readonly Guid _itemId = Guid.NewGuid();

    // What a plain read returns when TenantId is typed Metadata and ResultMessage Descriptive: both at their defaults.
    private ExecutionTrackingService Service()
    {
        var item = new ExecutionItem
        {
            Id = _itemId, RootExecutionItemId = _itemId, ItemType = "Job", Name = "monthly-sales", State = "Running",
            StartedAt = DateTimeOffset.UtcNow.AddMinutes(-1), TenantId = Guid.Empty, ResultMessage = null,
        };
        _gateway
            .Setup(g => g.Execute<IEnumerable<ExecutionItem>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<ExecutionItem>>.Success(new[] { item }));
        _gateway
            .Setup(g => g.Execute<IEnumerable<ExecutionEvent>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<ExecutionEvent>>.Success(Array.Empty<ExecutionEvent>()));
        _gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback((IDataCommand command, DataStoreTarget _, CancellationToken _) =>
            {
                if (command is UpdateCommand<ExecutionItem> update)
                    _updates.Add(update);
            })
            .ReturnsAsync(GenericResult<int>.Success(1));

        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(new SystemAuthenticationContext());
        return new ExecutionTrackingService(new StubGatewayProvider(_gateway.Object), NullLoggerFactory.Instance, accessor.Object, new ExecutionReachStore().Scopes(accessor.Object), "OpsDb");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStateChangeWritesOnlyTheStateAndItsTimesAndNeverTheTenantOrTheResultMessage()
    {
        var result = await Service().TransitionState(_itemId, ExecutionStateTypes.ByName("Completed"), cancellationToken: TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        var sets = _updates.ShouldHaveSingleItem().Sets.ShouldNotBeNull();
        sets.ShouldBe(["State", "StartedAt", "CompletedAt", "DurationMs"]);
        sets.ShouldNotContain("TenantId");
        sets.ShouldNotContain("ResultMessage");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheEndOfARunWritesItsResultAndItsStateAndNeverTheTenant()
    {
        var result = await Service().Complete(_itemId, success: false, resultCode: "Failed", resultMessage: "the load failed",
            cancellationToken: TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _updates.Select(u => u.Sets).ShouldBe([["ResultCode", "ResultMessage"], ["State", "StartedAt", "CompletedAt", "DurationMs"]]);
        _updates.ShouldAllBe(u => !u.Sets!.Contains("TenantId"));
    }
}

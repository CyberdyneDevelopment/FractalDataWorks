using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Agents.Abstractions;

namespace Fdw.Services.Agents.Tests;

/// <summary>
/// FDW-6830: the agent action service hands a cancelled read or write up as the cancel (result code 10010), never as "the list failed", "the action was not found" or "the review failed".
/// </summary>
public sealed class AgentActionCancelTests
{
    private const string Read = "agent-actions:read";
    private const string Manage = "agent-actions:manage";

    private static readonly Guid Tenant = Guid.NewGuid();

    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static void ShouldBeCancelled(Result result)
    {
        result.IsSuccess.ShouldBeFalse();
        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    private static AgentActionRowsStore StoreWithOnePendingAction(string permission)
    {
        var store = new AgentActionRowsStore();
        store.Pending(Tenant);
        store.SignIn(Tenant, permission);
        return store;
    }

    [Fact]
    public async Task AListWhoseReadWasCancelledPassesTheCancelUp()
    {
        var store = StoreWithOnePendingAction(Read);
        store.ReadAnswer = Cancelled<IEnumerable<AgentActionRecord>>();

        var result = await store.Service.List(null, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task AGetWhoseReadWasCancelledPassesTheCancelUp()
    {
        var store = StoreWithOnePendingAction(Read);
        store.ReadAnswer = Cancelled<IEnumerable<AgentActionRecord>>();

        var result = await store.Service.Get(store.Actions[0].Id, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task AReviewWhoseReadWasCancelledPassesTheCancelUpAndLeavesTheActionPending()
    {
        var store = StoreWithOnePendingAction(Manage);
        store.ReadAnswer = Cancelled<IEnumerable<AgentActionRecord>>();

        var result = await store.Service.Approve(store.Actions[0].Id, "reviewer", TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
        store.Actions[0].Status.ShouldBe("Pending");
    }

    [Fact]
    public async Task AReviewWhoseWriteWasCancelledPassesTheCancelUp()
    {
        var store = StoreWithOnePendingAction(Manage);
        store.WriteAnswer = Cancelled<int>();

        var result = await store.Service.Deny(store.Actions[0].Id, "reviewer", TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }
}

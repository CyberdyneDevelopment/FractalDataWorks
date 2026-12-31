using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Services.Hosts;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// FDW-9209: every read of the run history carries the term of the caller's tenant scope, and the answer to a caller is the runs of the tenants it reaches and no others.
/// The store holds the runs of two tenants, one pipeline name used by both, and the tests count what each caller reads.
/// </summary>
// It sets PipelineServiceTypes.OperationalConnection, a value the whole process reads, so it runs one after another with the other classes that set it or
// register the pipeline options, in one collection (FDW-8934: a class can be in one collection only, and one class does both).
[Collection("PipelineTypes.Registration")]
public sealed class PipelineExecutionHistoryTenantTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static readonly PipelineExecutionDbRecord OrdersOfA = Run(TenantA, "Orders", "Running");
    private static readonly PipelineExecutionDbRecord BillingOfA = Run(TenantA, "Billing", "Running");
    private static readonly PipelineExecutionDbRecord OrdersOfB = Run(TenantB, "Orders", "Succeeded");
    private static readonly PipelineExecutionDbRecord OfTheSystemTenant = Run(AuthConstants.SystemTenantId, "Housekeeping", "Succeeded");

    private static readonly PipelineExecutionDbRecord[] Store = [OrdersOfA, BillingOfA, OrdersOfB, OfTheSystemTenant];

    private static readonly IHostPipelineRuns Runs = new HostPipelineRuns("FdwReferenceApi", "OpsDb", carriesOutRuns: false, takesQueuedRuns: false);

    [Fact]
    public async Task A_page_for_one_tenant_reads_only_its_runs_even_when_another_tenant_uses_the_same_pipeline_name()
    {
        var read = await PipelineExecutionHistory.Page(
            Gateway(), Runs, NullLogger<PipelineExecutionHistoryTenantTests>.Instance, ExecutionTenantScope.Only(TenantB), Equal("PipelineName", "Orders"), 0, 100, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue();
        read.ShouldHaveSucceeded().Select(run => run.Id).ShouldBe([OrdersOfB.Id]);
    }

    [Fact]
    public async Task A_page_asked_with_no_condition_still_reads_only_the_callers_tenant()
    {
        var read = await PipelineExecutionHistory.Page(
            Gateway(), Runs, NullLogger<PipelineExecutionHistoryTenantTests>.Instance, ExecutionTenantScope.Only(TenantA), null, 0, 100, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue();
        read.ShouldHaveSucceeded().Select(run => run.Id).ShouldBe([OrdersOfA.Id, BillingOfA.Id], ignoreOrder: true);
    }

    [Fact]
    public async Task A_count_for_one_tenant_counts_only_its_runs()
    {
        var counted = await PipelineExecutionHistory.Count(
            Gateway(), Runs, NullLogger<ListPipelineHistoryEndpointBase>.Instance, ExecutionTenantScope.Only(TenantB), Equal("PipelineName", "Orders"), TestContext.Current.CancellationToken);

        counted.IsSuccess.ShouldBeTrue();
        counted.ShouldHaveSucceeded().ShouldBe(1);
    }

    [Fact]
    public async Task A_run_of_another_tenant_read_by_its_id_is_no_run_at_all()
    {
        var ofOther = await PipelineExecutionHistory.ById(Gateway(), Runs, NullLogger<GetPipelineExecutionEndpointBase>.Instance, ExecutionTenantScope.Only(TenantB), OrdersOfA.Id, TestContext.Current.CancellationToken);
        var missing = await PipelineExecutionHistory.ById(Gateway(), Runs, NullLogger<GetPipelineExecutionEndpointBase>.Instance, ExecutionTenantScope.Only(TenantB), Guid.CreateVersion7(), TestContext.Current.CancellationToken);
        var own = await PipelineExecutionHistory.ById(Gateway(), Runs, NullLogger<GetPipelineExecutionEndpointBase>.Instance, ExecutionTenantScope.Only(TenantA), OrdersOfA.Id, TestContext.Current.CancellationToken);

        ofOther.IsNone.ShouldBeTrue(ofOther.CurrentMessage);
        missing.IsNone.ShouldBeTrue(missing.CurrentMessage);
        own.ShouldHaveSucceeded().ShouldNotBeNull().Id.ShouldBe(OrdersOfA.Id);
    }

    [Fact]
    public async Task A_caller_that_reaches_every_tenant_reads_every_run_and_one_that_reaches_every_tenant_but_the_system_tenant_reads_all_the_others()
    {
        var everything = await PipelineExecutionHistory.Page(Gateway(), Runs, NullLogger<PipelineExecutionHistoryTenantTests>.Instance, ExecutionTenantScope.Everything, null, 0, 100, TestContext.Current.CancellationToken);
        var everyBut = await PipelineExecutionHistory.Page(
            Gateway(), Runs, NullLogger<PipelineExecutionHistoryTenantTests>.Instance, ExecutionTenantScope.EveryBut(AuthConstants.SystemTenantId), null, 0, 100, TestContext.Current.CancellationToken);

        everything.ShouldHaveSucceeded().Count.ShouldBe(4);
        everyBut.ShouldHaveSucceeded().Select(run => run.Id).ShouldBe([OrdersOfA.Id, BillingOfA.Id, OrdersOfB.Id], ignoreOrder: true);
    }

    [Fact]
    public async Task A_caller_that_acts_in_no_tenant_is_refused_with_a_code()
    {
        var reach = await PipelineExecutionHistory.ReachOf(Services(ExecutionTenantScope.Nothing), NullLogger<PipelineExecutionHistoryTenantTests>.Instance, TestContext.Current.CancellationToken);

        reach.IsFailure.ShouldBeTrue();
        reach.HasSucceeded(out _).ShouldBeFalse();
        reach.Messages[^1].Code.ShouldBe("PIPELINESANSWERS-100014");
    }

    [Fact]
    public async Task A_reach_that_could_not_be_read_is_that_failure_and_neither_every_tenant_nor_an_empty_answer()
    {
        var scopes = new Mock<IExecutionTenantScopes>();
        scopes.Setup(s => s.ToReachRows(It.IsAny<IAuthenticationContext?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("the setting could not be read")));

        var reach = await PipelineExecutionHistory.ReachOf(Services(scopes.Object), NullLogger<PipelineExecutionHistoryTenantTests>.Instance, TestContext.Current.CancellationToken);

        reach.IsFailure.ShouldBeTrue();
        reach.HasSucceeded(out _).ShouldBeFalse();
        reach.Messages.Select(message => message.Message).ShouldContain("the setting could not be read");
        reach.Messages.Select(message => message.Code).ShouldNotContain("PIPELINESANSWERS-100014");
    }

    [Fact]
    public async Task A_caller_that_reaches_a_tenant_is_given_that_scope()
    {
        var reach = await PipelineExecutionHistory.ReachOf(Services(ExecutionTenantScope.Only(TenantB)), NullLogger<PipelineExecutionHistoryTenantTests>.Instance, TestContext.Current.CancellationToken);

        reach.IsSuccess.ShouldBeTrue();
        reach.ShouldHaveSucceeded().TenantId.ShouldBe(TenantB);
    }

    private static PipelineExecutionDbRecord Run(Guid tenant, string pipeline, string status) =>
        new() { Id = Guid.CreateVersion7(), TenantId = tenant, PipelineName = pipeline, Status = status };

    private static FilterExpression Equal(string property, string value) =>
        new() { Root = new FilterCondition { PropertyName = property, Operator = FilterOperators.ByName("Equal"), Value = value } };

    private static ServiceProvider Services(ExecutionTenantScope scope)
    {
        var scopes = new Mock<IExecutionTenantScopes>();
        scopes.Setup(s => s.ToReachRows(It.IsAny<IAuthenticationContext?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExecutionTenantScope>.Succeeded(scope));
        return Services(scopes.Object);
    }

    private static ServiceProvider Services(IExecutionTenantScopes scopes)
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        return new ServiceCollection().AddSingleton(scopes).AddSingleton(accessor.Object).BuildServiceProvider();
    }

    // The operational store holding Store: it answers a read with the rows the command's filter holds of, so what a call reads is what its filter asks.
    private static IDataGateway Gateway()
    {
        var gateway = new Mock<IDataGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<PipelineExecutionDbRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) =>
            {
                var query = (QueryCommand<PipelineExecutionDbRecord>)command;
                IEnumerable<PipelineExecutionDbRecord> rows = Store.Where(run => Holds(query.Filter?.Root, run));
                if (query.Paging is { Take: { } take } paging)
                    rows = rows.Skip(paging.Skip).Take(take);
                return Task.FromResult<Result<IEnumerable<PipelineExecutionDbRecord>>>(Result<IEnumerable<PipelineExecutionDbRecord>>.Succeeded(rows.ToList()));
            });
        gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) =>
            {
                var query = (QueryCommand<Dictionary<string, object?>>)command;
                return Task.FromResult<Result<IEnumerable<Dictionary<string, object?>>>>(Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(
                    [new Dictionary<string, object?> { ["Total"] = Store.Count(run => Holds(query.Filter?.Root, run)) }]));
            });
        return gateway.Object;
    }

    private static bool Holds(IFilterNode? node, PipelineExecutionDbRecord run) => node switch
    {
        null => true,
        FilterGroup group when group.Operator == LogicalOperator.And => group.Nodes.All(inner => Holds(inner, run)),
        FilterGroup group => group.Nodes.Any(inner => Holds(inner, run)),
        FilterCondition condition => Compare(condition, run),
        _ => throw new NotSupportedException($"The store of this test does not read a {node.GetType().Name}."),
    };

    private static bool Compare(FilterCondition condition, PipelineExecutionDbRecord run)
    {
        object? held = condition.PropertyName switch
        {
            "TenantId" => run.TenantId,
            "Id" => run.Id,
            "PipelineName" => run.PipelineName,
            "Status" => run.Status,
            _ => throw new NotSupportedException($"The store of this test holds no column {condition.PropertyName}."),
        };

        return condition.Operator.Name switch
        {
            "Equal" => Equals(held, condition.Value),
            "NotEqual" => !Equals(held, condition.Value),
            _ => throw new NotSupportedException($"The store of this test does not read the operator {condition.Operator.Name}."),
        };
    }
}

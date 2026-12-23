using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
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
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Services.Hosts;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// FDW-8711: GET /etl/pipelines/status says a pipeline is executing when it has a run stored as Running, and answers a read that failed with that
/// failure, never 200 with an empty list.
/// </summary>
[Collection(nameof(PipelineOperationalConnectionCollection))]
public class BulkPipelineStatusEndpointTests
{
    private const string Loading = "zzLoading";
    private const string Idle = "zzIdle";

    private static IGenericResult<IEnumerable<Dictionary<string, object?>>> RunningOf(params string[] names) =>
        GenericResult<IEnumerable<Dictionary<string, object?>>>.Success(names.Select(n => new Dictionary<string, object?>(StringComparer.Ordinal) { ["PipelineName"] = n, ["Runs"] = 1 }).ToList());

    private static readonly IGenericResult<IEnumerable<Dictionary<string, object?>>> RunsUnreadable =
        GenericResult<IEnumerable<Dictionary<string, object?>>>.Failure(new GenericMessage("the operational store could not be read"));

    [Fact]
    public async Task A_pipeline_with_a_run_stored_as_Running_is_executing_and_the_others_are_not()
    {
        var answer = await Status.Ask(pipelinesRead: true, RunningOf(Loading));

        answer.Status.ShouldBe(StatusCodes.Status200OK);
        answer.Executing.ShouldBe(new Dictionary<string, bool>(StringComparer.Ordinal) { [Loading] = true, [Idle] = false });
    }

    [Fact]
    public async Task No_run_stored_as_Running_means_no_pipeline_is_executing()
    {
        var answer = await Status.Ask(pipelinesRead: true, RunningOf());

        answer.Status.ShouldBe(StatusCodes.Status200OK);
        answer.Executing.Values.ShouldAllBe(executing => !executing);
    }

    [Fact]
    public async Task A_pipelines_read_that_failed_answers_its_failure_and_no_list()
    {
        var answer = await Status.Ask(pipelinesRead: false, RunningOf(Loading));

        answer.Status.ShouldBeGreaterThanOrEqualTo(StatusCodes.Status400BadRequest);
        answer.Executing.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_runs_read_that_failed_answers_its_failure_and_no_list()
    {
        var answer = await Status.Ask(pipelinesRead: true, RunsUnreadable);

        answer.Status.ShouldBeGreaterThanOrEqualTo(StatusCodes.Status400BadRequest);
        answer.Executing.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_running_read_asks_for_the_runs_of_the_callers_tenant_only()
    {
        var tenant = Guid.Parse("22222222-2222-2222-2222-222222222222");

        var answer = await Status.Ask(pipelinesRead: true, RunningOf(Loading), ExecutionTenantScope.Only(tenant));

        answer.Status.ShouldBe(StatusCodes.Status200OK);
        Status.AskedTenants.ShouldBe([tenant]);
    }

    [Fact]
    public async Task A_caller_that_reaches_no_tenant_is_refused_and_no_run_is_read()
    {
        var answer = await Status.Ask(pipelinesRead: true, RunningOf(Loading), ExecutionTenantScope.Nothing);

        answer.Status.ShouldBe(StatusCodes.Status403Forbidden);
        answer.Executing.ShouldBeEmpty();
        Status.AskedTenants.ShouldBeEmpty();
    }

    /// <summary>The endpoint over stand-in stores: the platform store holds two pipelines, the operational store the runs given.</summary>
    private sealed class Status(IConfigurationGatewayProvider configurationGateways)
        : BulkPipelineStatusEndpointBase(NullLogger.Instance, configurationGateways)
    {
        // The tenants the running read asked for in the one query it ran; empty when it ran none or asked for no tenant.
        internal static IReadOnlyList<Guid> AskedTenants { get; private set; } = [];

        internal static Task<(int Status, Dictionary<string, bool> Executing)> Ask(
            bool pipelinesRead, IGenericResult<IEnumerable<Dictionary<string, object?>>> running) =>
            Ask(pipelinesRead, running, ExecutionTenantScope.Everything);

        internal static async Task<(int Status, Dictionary<string, bool> Executing)> Ask(
            bool pipelinesRead, IGenericResult<IEnumerable<Dictionary<string, object?>>> running, ExecutionTenantScope reach)
        {
            AskedTenants = [];
            var main = new Mock<IDataGateway>();
            main.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) => AskedTenants = TenantsAskedBy(command))
                .ReturnsAsync(running);
            var scopes = new Mock<IExecutionTenantScopes>();
            scopes.Setup(s => s.ToReachRows(It.IsAny<IAuthenticationContext?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(GenericResult<ExecutionTenantScope>.Success(reach));
            var gateways = new Mock<IDataGatewayProvider>();
            gateways.Setup(p => p.ByName(DataGatewayNames.HostServices)).Returns(main.Object);

            using var body = new MemoryStream();
            var endpoint = Factory.Create<Status>(
                context =>
                {
                    context.Response.Body = body;
                    context.AddTestServices(services =>
                    {
                        services.AddSingleton(gateways.Object);
                        services.AddSingleton<IHostPipelineRuns>(new HostPipelineRuns("FdwReferenceApi", "OpsDb", carriesOutRuns: false, takesQueuedRuns: false));
                        services.AddSingleton(scopes.Object);
                        services.AddSingleton(new Mock<IAuthenticationContextAccessor>().Object);
                    });
                },
                Platform(pipelinesRead));
            await endpoint.HandleAsync(TestContext.Current.CancellationToken);

            var status = endpoint.HttpContext.Response.StatusCode;
            var executing = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (status == StatusCodes.Status200OK)
            {
                using var answer = JsonDocument.Parse(Encoding.UTF8.GetString(body.ToArray()));
                foreach (var pipeline in Member(answer.RootElement, "pipelines").EnumerateArray())
                    executing[Member(pipeline, "name").GetString()!] = Member(pipeline, "isExecuting").GetBoolean();
            }

            return (status, executing);
        }

        // The values of the TenantId conditions in the filter the command carries, whatever depth they sit at.
        private static IReadOnlyList<Guid> TenantsAskedBy(IDataCommand command) =>
            command is QueryCommand<Dictionary<string, object?>> { Filter.Root: { } root } ? [.. TenantTerms(root)] : [];

        private static IEnumerable<Guid> TenantTerms(IFilterNode node) => node switch
        {
            FilterCondition { PropertyName: "TenantId", Value: Guid tenant } => [tenant],
            FilterGroup group => group.Nodes.SelectMany(TenantTerms),
            _ => [],
        };

        private static IConfigurationGatewayProvider Platform(bool pipelinesRead)
        {
            var gateway = new Mock<IConfigurationGateway>();
            gateway.Setup(g => g.Execute<IEnumerable<PipelineStatusRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(pipelinesRead
                    ? GenericResult<IEnumerable<PipelineStatusRecord>>.Success([new PipelineStatusRecord(Guid.CreateVersion7(), Loading, "Graph"), new PipelineStatusRecord(Guid.CreateVersion7(), Idle, "Graph")])
                    : GenericResult<IEnumerable<PipelineStatusRecord>>.Failure(new GenericMessage("the platform store could not be read")));
            var provider = new Mock<IConfigurationGatewayProvider>();
            provider.Setup(p => p.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
            return provider.Object;
        }

        // The test host may write a member in either case; the client reads it by name.
        private static JsonElement Member(JsonElement from, string name) =>
            from.EnumerateObject().First(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).Value;
    }
}

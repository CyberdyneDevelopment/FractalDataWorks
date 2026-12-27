using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// GET /etl/pipelines/status answers with the stored pipelines, marks one as executing when a run of it is in the state Running (FDW-8711), by the pipeline's Id
/// (FDW-10850), and answers a read that failed with that failure, never 200 with an empty list.
/// </summary>
public class BulkPipelineStatusEndpointTests
{
    private const string Orders = "zzOrders";

    private static readonly Guid OrdersOfA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid OrdersOfB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001");
    private static readonly Guid Idle = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");

    private static readonly IGenericResult<IReadOnlyList<IExecutionItem>> RunsUnreadable =
        GenericResult<IReadOnlyList<IExecutionItem>>.Failure(new GenericMessage("the operational store could not be read"));

    private static IGenericResult<IReadOnlyList<IExecutionItem>> Runs(params (Guid? Pipeline, IExecutionStateType State)[] runs) =>
        GenericResult<IReadOnlyList<IExecutionItem>>.Success([.. runs.Select(run =>
        {
            var item = new Mock<IExecutionItem>();
            item.SetupGet(i => i.SubjectId).Returns(run.Pipeline);
            item.SetupGet(i => i.State).Returns(run.State);
            return item.Object;
        })]);

    [Fact]
    public async Task Of_two_tenants_pipelines_of_one_name_only_the_one_that_runs_is_executing()
    {
        var answer = await Status.Ask(Stored(), Runs((OrdersOfA, ExecutionStateTypes.Running)));

        answer.Status.ShouldBe(StatusCodes.Status200OK);
        answer.Pipelines.ShouldBe([(OrdersOfA, Orders, "Graph", true), (OrdersOfB, Orders, "Graph", false), (Idle, "zzIdle", "Graph", false)], ignoreOrder: true);
    }

    [Fact]
    public async Task A_run_that_waits_to_start_and_a_run_without_a_pipeline_mark_none()
    {
        var answer = await Status.Ask(Stored(), Runs((OrdersOfA, ExecutionStateTypes.Initialized), (null, ExecutionStateTypes.Running)));

        answer.Status.ShouldBe(StatusCodes.Status200OK);
        answer.Pipelines.Count.ShouldBe(3);
        answer.Pipelines.ShouldAllBe(pipeline => !pipeline.Executing);
    }

    [Fact]
    public async Task The_pipelines_are_read_from_the_table_they_are_stored_in()
    {
        await Status.Ask(Stored(), Runs());

        Status.AskedTables.ShouldBe([("pipe", "Pipeline")]);
    }

    [Fact]
    public async Task A_pipelines_read_that_failed_answers_its_failure_and_no_list()
    {
        var answer = await Status.Ask(
            GenericResult<IEnumerable<PipelineDomainConfiguration>>.Failure(new GenericMessage("the platform store could not be read")), Runs((OrdersOfA, ExecutionStateTypes.Running)));

        answer.Status.ShouldBeGreaterThanOrEqualTo(StatusCodes.Status400BadRequest);
        answer.Pipelines.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_pipeline_without_a_kind_is_a_failure()
    {
        var answer = await Status.Ask(
            GenericResult<IEnumerable<PipelineDomainConfiguration>>.Success([new PipelineDomainConfiguration { Id = Idle, Name = "zzIdle", Domain = "Pipeline" }]), Runs());

        answer.Status.ShouldBeGreaterThanOrEqualTo(StatusCodes.Status400BadRequest);
        answer.Pipelines.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_runs_read_that_failed_answers_its_failure_and_no_list()
    {
        var answer = await Status.Ask(Stored(), RunsUnreadable);

        answer.Status.ShouldBeGreaterThanOrEqualTo(StatusCodes.Status400BadRequest);
        answer.Pipelines.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_caller_that_reaches_no_tenant_is_refused_and_no_run_is_read()
    {
        var answer = await Status.Ask(Stored(), Runs((OrdersOfA, ExecutionStateTypes.Running)), ExecutionTenantScope.Nothing);

        answer.Status.ShouldBe(StatusCodes.Status403Forbidden);
        answer.Pipelines.ShouldBeEmpty();
        Status.RunsWereRead.ShouldBeFalse();
    }

    private static IGenericResult<IEnumerable<PipelineDomainConfiguration>> Stored() =>
        GenericResult<IEnumerable<PipelineDomainConfiguration>>.Success([Row(OrdersOfA, Orders), Row(OrdersOfB, Orders), Row(Idle, "zzIdle")]);

    private static PipelineDomainConfiguration Row(Guid id, string name) =>
        new() { Id = id, Name = name, Domain = "Pipeline", Implementation = "Graph" };

    /// <summary>The endpoint over the real pipeline provider: the platform store answers with the rows given, the tracker with the runs given.</summary>
    private sealed class Status(IConfigurationGatewayProvider configurationGateways)
        : BulkPipelineStatusEndpointBase(NullLogger.Instance, configurationGateways)
    {
        // The path and container of each read of the platform store.
        internal static List<(string? Path, string Container)> AskedTables { get; } = [];

        internal static bool RunsWereRead { get; private set; }

        internal static Task<(int Status, List<(Guid Id, string Name, string Kind, bool Executing)> Pipelines)> Ask(
            IGenericResult<IEnumerable<PipelineDomainConfiguration>> pipelines, IGenericResult<IReadOnlyList<IExecutionItem>> runs) =>
            Ask(pipelines, runs, ExecutionTenantScope.Everything);

        internal static async Task<(int Status, List<(Guid Id, string Name, string Kind, bool Executing)> Pipelines)> Ask(
            IGenericResult<IEnumerable<PipelineDomainConfiguration>> pipelines, IGenericResult<IReadOnlyList<IExecutionItem>> runs, ExecutionTenantScope reach)
        {
            AskedTables.Clear();
            RunsWereRead = false;
            var tracker = new Mock<IExecutionTracker>(MockBehavior.Strict);
            tracker.Setup(t => t.Running(ExecutionItemTypes.Job, null, It.IsAny<CancellationToken>()))
                .Callback(() => RunsWereRead = true)
                .ReturnsAsync(runs);
            var scopes = new Mock<IExecutionTenantScopes>();
            scopes.Setup(s => s.ToReachRows(It.IsAny<IAuthenticationContext?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(GenericResult<ExecutionTenantScope>.Success(reach));
            var platform = Platform(pipelines);

            using var body = new MemoryStream();
            var endpoint = Factory.Create<Status>(
                context =>
                {
                    context.Response.Body = body;
                    context.AddTestServices(services =>
                    {
                        services.AddSingleton(Provider(platform));
                        services.AddSingleton(tracker.Object);
                        services.AddSingleton(scopes.Object);
                        services.AddSingleton(new Mock<IAuthenticationContextAccessor>().Object);
                    });
                },
                platform);
            await endpoint.HandleAsync(TestContext.Current.CancellationToken);

            var status = endpoint.HttpContext.Response.StatusCode;
            if (status != StatusCodes.Status200OK)
                return (status, []);

            using var answer = JsonDocument.Parse(Encoding.UTF8.GetString(body.ToArray()));
            return (status, [.. Member(answer.RootElement, "pipelines").EnumerateArray().Select(pipeline => (
                Member(pipeline, "id").GetGuid(), Member(pipeline, "name").GetString()!, Member(pipeline, "pipelineType").GetString()!, Member(pipeline, "isExecuting").GetBoolean()))]);
        }

        private static PipelineServiceConfigurationProvider Provider(IConfigurationGatewayProvider platform) => new(
            NullLogger<PipelineServiceConfigurationProvider>.Instance, platform, "PlatformConfiguration", "pipe", "Pipeline", new UnavailablePlacement(),
            new Mock<IDescriptionWriter>(MockBehavior.Strict).Object, new Mock<IDescriptionReader>(MockBehavior.Strict).Object,
            new Mock<IDescriptionQueries>(MockBehavior.Strict).Object, [], new UnavailableAppLinks());

        // The platform store: it declares the pipeline container with its key, which orders a page, and answers a read of it with the rows given.
        private static IConfigurationGatewayProvider Platform(IGenericResult<IEnumerable<PipelineDomainConfiguration>> pipelines)
        {
            var id = new Mock<IDataField>();
            id.SetupGet(f => f.Name).Returns("Id");
            var keyField = new Mock<IContainerKeyField>();
            keyField.SetupGet(f => f.LocalField).Returns(id.Object);
            var key = new Mock<IContainerKey>();
            key.SetupGet(k => k.KeyFields).Returns([keyField.Object]);
            var container = new Mock<IDataContainer>();
            container.SetupGet(c => c.Keys).Returns([key.Object]);
            var path = new Mock<IDataNodePath>();
            path.Setup(p => p.Container("Pipeline")).Returns(GenericResult<IDataContainer>.Success(container.Object));
            var store = new Mock<IDataStore>();
            store.SetupGet(s => s.Name).Returns("PlatformConfiguration");
            store.Setup(s => s.Path("pipe")).Returns(GenericResult<IDataNodePath>.Success(path.Object));

            var gateway = new Mock<IConfigurationGateway>();
            gateway.SetupGet(g => g.DataStores).Returns([store.Object]);
            gateway.Setup(g => g.Execute<IEnumerable<PipelineDomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .Callback<IDataCommand, DataStoreTarget, CancellationToken>((_, target, _) => AskedTables.Add((target.Path, target.Container)))
                .ReturnsAsync(pipelines);
            var provider = new Mock<IConfigurationGatewayProvider>();
            provider.Setup(p => p.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
            return provider.Object;
        }

        // The test host may write a member in either case; the client reads it by name.
        private static JsonElement Member(JsonElement from, string name) =>
            from.EnumerateObject().First(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).Value;
    }
}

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
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// FDW-8711: GET /etl/pipelines/status says a pipeline is executing when it has a run stored as Running, and answers a read that failed with that
/// failure, never 200 with an empty list.
/// </summary>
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

    /// <summary>The endpoint over stand-in stores: the platform store holds two pipelines, the operational store the runs given.</summary>
    private sealed class Status(IConfigurationGatewayProvider configurationGateways)
        : BulkPipelineStatusEndpointBase(NullLogger.Instance, configurationGateways)
    {
        internal static async Task<(int Status, Dictionary<string, bool> Executing)> Ask(
            bool pipelinesRead, IGenericResult<IEnumerable<Dictionary<string, object?>>> running)
        {
            PipelineServiceTypes.OperationalConnection = "OpsDb";
            var main = new Mock<IDataGateway>();
            main.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(running);
            var gateways = new Mock<IDataGatewayProvider>();
            gateways.Setup(p => p.ByName(DataGatewayNames.Main)).Returns(main.Object);

            using var body = new MemoryStream();
            var endpoint = Factory.Create<Status>(
                context =>
                {
                    context.Response.Body = body;
                    context.AddTestServices(services => services.AddSingleton(gateways.Object));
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

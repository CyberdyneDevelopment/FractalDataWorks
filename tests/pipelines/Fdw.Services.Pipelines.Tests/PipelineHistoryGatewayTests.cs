using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Hosts;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Fdw.Services.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// The run history routes (FDW-10431): each reads through the gateway of the host's own services, which reaches a declared operational store as the caller, and
/// asks for the runs of the caller's tenant only.
/// </summary>
[Collection("PipelineTypes.Registration")]
public sealed class PipelineHistoryGatewayTests
{
    private const string Pipeline = "zzNightly";
    private static readonly Guid Tenant = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Run = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private readonly List<DataStoreTarget> _read = [];
    private readonly List<Guid> _tenants = [];

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheListOfRunsIsReadThroughTheGatewayOfTheHostsServices()
    {
        var (status, body) = await Ask<Listed>((endpoint, ct) => endpoint.HandleAsync(new ListPipelineHistoryRequest { Page = 1, PageSize = 25 }, ct));

        Judge(status, body, reads: 2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheRunsOfAPipelineAreReadThroughTheGatewayOfTheHostsServices()
    {
        var (status, body) = await Ask<OfAPipeline>((endpoint, ct) => endpoint.HandleAsync(new GetPipelineStatusRequest { Name = Pipeline }, ct));

        Judge(status, body, reads: 1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task OneRunIsReadThroughTheGatewayOfTheHostsServices()
    {
        var (status, body) = await Ask<One>((endpoint, ct) => endpoint.HandleAsync(new GetPipelineExecutionRequest { ExecutionId = Run }, ct));

        Judge(status, body, reads: 1);
    }

    private void Judge(int status, string body, int reads)
    {
        status.ShouldBe(StatusCodes.Status200OK, body);
        body.ShouldContain(Pipeline);
        _read.ShouldBe(Enumerable.Repeat(new DataStoreTarget("OpsDb", "etl", "PipelineExecution"), reads));
        _tenants.ShouldBe(Enumerable.Repeat(Tenant, reads));
    }

    private async Task<(int Status, string Body)> Ask<TEndpoint>(Func<TEndpoint, CancellationToken, Task> handle)
        where TEndpoint : class, IEndpoint
    {
        // Strict: a route that asks for another gateway fails.
        var gateways = new Mock<IDataGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(p => p.ByName(DataGatewayNames.HostServices)).Returns(Store());
        var scopes = new Mock<IExecutionTenantScopes>();
        scopes.Setup(s => s.ToReachRows(It.IsAny<IAuthenticationContext?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExecutionTenantScope>.Succeeded(ExecutionTenantScope.Only(Tenant)));

        using var body = new MemoryStream();
        var endpoint = Factory.Create<TEndpoint>(
            context =>
            {
                context.Response.Body = body;
                context.AddTestServices(services =>
                {
                    services.AddSingleton<IHostPipelineRuns>(new HostPipelineRuns("FdwReferenceApi", "OpsDb", carriesOutRuns: false, takesQueuedRuns: false));
                    services.AddSingleton(scopes.Object);
                    services.AddSingleton(new Mock<IAuthenticationContextAccessor>().Object);
                    services.AddSingleton(PageSizes());
                });
            },
            gateways.Object);
        await handle(endpoint, TestContext.Current.CancellationToken);

        return (endpoint.HttpContext.Response.StatusCode, Encoding.UTF8.GetString(body.ToArray()));
    }

    private IDataGateway Store()
    {
        var gateway = new Mock<IDataGateway>();
        gateway
            .Setup(g => g.Execute<IEnumerable<PipelineExecutionDbRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, target, _) => Asked(target, ((QueryCommand<PipelineExecutionDbRecord>)command).Filter))
            .ReturnsAsync(Result<IEnumerable<PipelineExecutionDbRecord>>.Succeeded(
                [new PipelineExecutionDbRecord { Id = Run, TenantId = Tenant, PipelineName = Pipeline, Status = "Succeeded" }]));
        gateway
            .Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, target, _) => Asked(target, ((QueryCommand<Dictionary<string, object?>>)command).Filter))
            .ReturnsAsync(Result<IEnumerable<Dictionary<string, object?>>>.Succeeded([new Dictionary<string, object?>(StringComparer.Ordinal) { ["Total"] = 1 }]));
        return gateway.Object;
    }

    private void Asked(DataStoreTarget target, IFilterExpression? filter)
    {
        _read.Add(target);
        _tenants.AddRange(TenantTerms(filter?.Root));
    }

    private static IEnumerable<Guid> TenantTerms(IFilterNode? node) => node switch
    {
        FilterCondition { PropertyName: "TenantId", Value: Guid tenant } => [tenant],
        FilterGroup group => group.Nodes.SelectMany(TenantTerms),
        _ => [],
    };

    private static IEffectiveSettingsProvider PageSizes()
    {
        var settings = new Mock<IEffectiveSettingsProvider>();
        settings
            .Setup(s => s.Read<int>(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(100)));
        return settings.Object;
    }

    private sealed class Listed(IDataGatewayProvider gateways) : ListPipelineHistoryEndpointBase(NullLogger<ListPipelineHistoryEndpointBase>.Instance, gateways);

    private sealed class OfAPipeline(IDataGatewayProvider gateways) : GetPipelineHistoryEndpointBase(NullLogger<GetPipelineHistoryEndpointBase>.Instance, gateways);

    private sealed class One(IDataGatewayProvider gateways) : GetPipelineExecutionEndpointBase(NullLogger<GetPipelineExecutionEndpointBase>.Instance, gateways);
}

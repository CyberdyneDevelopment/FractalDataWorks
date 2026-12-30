using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Transformations.Configuration;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Content;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Rights;
using Fdw.Services.Etl.Transforms;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Content;
using Fdw.Services.Pipelines.Abstractions.Rights;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Rights;

/// <summary>
/// FDW-11040: the save gate over the real closure reader and content form. One schedule of another person runs "Nightly", which starts "Child", calls "Later"
/// (not there yet), applies a transformation in a stage and reads a data set that applies another.
/// </summary>
[Trait("Category", "Security")]
public sealed class RunContentSaveGateTests
{
    private static readonly Guid Nightly = Guid.Parse("11040000-0000-0000-0000-0000000000f1");
    private static readonly Guid Child = Guid.Parse("11040000-0000-0000-0000-0000000000f2");
    private static readonly Guid StageTool = Guid.Parse("11040000-0000-0000-0000-0000000000f3");
    private static readonly Guid ThroughDataSet = Guid.Parse("11040000-0000-0000-0000-0000000000f4");
    private static readonly Guid Grant = Guid.Parse("11040000-0000-0000-0000-0000000000f5");

    private static readonly string[] Kinds = [RunRightsHolderKinds.Schedule, RunRightsHolderKinds.Webhook];

    private readonly RightsCaller _caller = new();
    private readonly RunGrant _grant = new() { Id = Grant, PersonId = Guid.CreateVersion7(), ExpiresAt = DateTimeOffset.UtcNow.AddDays(1) };
    private readonly List<string> _missing = [];
    private bool _holdersFail;
    private bool _dataSetFails;

    public RunContentSaveGateTests()
    {
        // The pipeline and component types register themselves when their assembly is first used.
        RuntimeHelpers.RunModuleConstructor(typeof(InteractivePipelineType).Module.ModuleHandle);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("its own pipeline")]
    [InlineData("a child it starts")]
    [InlineData("a transformation of a stage")]
    [InlineData("a transformation through a data set")]
    [InlineData("the delete of a child it starts")]
    [InlineData("the delete of a transformation")]
    [InlineData("a new pipeline under a called name")]
    [InlineData("a rename to a called name")]
    public async Task AChangeOfWhatTheHolderRunsIsRefused(string change)
    {
        var detail = Refused(await Admits(Changed(change)));

        detail.Status.ShouldBe(403);
        detail.Text.ShouldContain("Schedule 'nightly'");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("layout only")]
    [InlineData("enable")]
    [InlineData("description only")]
    [InlineData("a new pipeline under a name nobody calls")]
    public async Task AChangeThatDoesNotChangeWhatARunDoesIsAdmitted(string change)
    {
        var admitted = await Admits(Changed(change));

        admitted.IsSuccess.ShouldBeTrue(admitted.CurrentMessage);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("expired")]
    [InlineData("revoked")]
    [InlineData("the caller's own")]
    public async Task AGrantThatEndedOrIsTheCallersOwnDoesNotBlock(string grant)
    {
        if (string.Equals(grant, "expired", StringComparison.Ordinal))
            _grant.ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1);
        else if (string.Equals(grant, "revoked", StringComparison.Ordinal))
            _grant.IsRevoked = true;
        else
            _grant.PersonId = RightsCaller.Person;

        var admitted = await Admits(Changed("its own pipeline"));

        admitted.IsSuccess.ShouldBeTrue(admitted.CurrentMessage);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(RunRightsHolderKinds.Schedule)]
    [InlineData(RunRightsHolderKinds.Webhook)]
    public async Task AMissingHolderContributorRefusesTheSave(string kind)
    {
        _missing.Add(kind);

        var detail = Refused(await Admits(Changed("its own pipeline")));

        detail.Status.ShouldBeGreaterThanOrEqualTo(500);
        detail.Text.ShouldContain($"cannot read {kind} rights");
        detail.Text.ShouldContain("Tell an administrator.");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("the holders")]
    [InlineData("a data set of the closure")]
    public async Task AFailedReadOfWhoseRightsRefusesTheSave(string read)
    {
        _holdersFail = string.Equals(read, "the holders", StringComparison.Ordinal);
        _dataSetFails = !_holdersFail;

        var detail = Refused(await Admits(Changed("its own pipeline")));

        detail.Status.ShouldBeGreaterThanOrEqualTo(500);
        detail.Text.ShouldContain("could not read whose rights");
        detail.Text.ShouldContain("Tell an administrator.");
    }

    // What the route answers: never a success and never 409.
    private static (int Status, string Text) Refused(Result result)
    {
        result.IsFailure.ShouldBeTrue("the save was not refused");
        var (status, problem) = ResultHttpStatusMapper.Map(result, new DefaultHttpContext());
        status.ShouldNotBe(409, result.CurrentMessage);
        return (status, problem.Detail.ShouldNotBeNull());
    }

    private static RunContentChange Changed(string change)
    {
        switch (change)
        {
            case "its own pipeline":
                return Pipeline(Nightly, Night(), Night(maxParallelRuns: 2));
            case "a child it starts":
                return Pipeline(Child, Named(Child, "Child"), Named(Child, "Child", maxParallelRuns: 2));
            case "a transformation of a stage":
                return Transformation(StageTool, Filter(StageTool, "Id > 0"), Filter(StageTool, "Id > 1"));
            case "a transformation through a data set":
                return Transformation(ThroughDataSet, Filter(ThroughDataSet, "Id > 0"), Filter(ThroughDataSet, "Id > 1"));
            case "the delete of a child it starts":
                return Pipeline(Child, Named(Child, "Child"), null);
            case "the delete of a transformation":
                return Transformation(StageTool, Filter(StageTool, "Id > 0"), null);
            case "a new pipeline under a called name":
                var made = Guid.CreateVersion7();
                return Pipeline(made, null, Named(made, "Later"));
            case "a rename to a called name":
                var renamed = Guid.CreateVersion7();
                return Pipeline(renamed, Named(renamed, "Other"), Named(renamed, "Later"));
            case "layout only":
                var moved = Night();
                moved.Components[0].LayoutX = 40;
                return Pipeline(Nightly, Night(), moved);
            case "enable":
                var off = Night();
                off.IsEnabled = false;
                return Pipeline(Nightly, Night(), off);
            case "description only":
                var described = Night();
                described.Description = "Loads the warehouse";
                return Pipeline(Nightly, Night(), described);
            default:
                var unrelated = Guid.CreateVersion7();
                return Pipeline(unrelated, null, Named(unrelated, "Unrelated"));
        }
    }

    private static RunContentChange Pipeline(Guid id, GraphPipelineConfiguration? before, GraphPipelineConfiguration? after)
        => new(RunContentKinds.Pipeline, id, before, after);

    private static RunContentChange Transformation(Guid id, FilterTransformationConfiguration before, FilterTransformationConfiguration? after)
        => new(RunContentKinds.Transformation, id, before, after);

    private static FilterTransformationConfiguration Filter(Guid id, string expression)
        => new() { Id = id, Name = $"filter-{id:N}", FilterExpression = expression };

    private static GraphPipelineConfiguration Named(Guid id, string name, int maxParallelRuns = 1) => new()
    {
        Id = id,
        Name = name,
        Implementation = "Graph",
        IsEnabled = true,
        MaxParallelRuns = maxParallelRuns,
    };

    private static GraphPipelineConfiguration Night(int maxParallelRuns = 1)
    {
        var night = Named(Nightly, "Nightly", maxParallelRuns);
        night.Components =
        [
            new PipelineComponentConfiguration { Id = Guid.Parse("11040000-0000-0000-0000-000000000101"), Name = "child", ComponentType = "ExecutePipeline", TargetPipeline = "Child" },
            new PipelineComponentConfiguration { Id = Guid.Parse("11040000-0000-0000-0000-000000000102"), Name = "later", ComponentType = "ExecutePipeline", TargetPipeline = "Later" },
            new PipelineComponentConfiguration
            {
                Id = Guid.Parse("11040000-0000-0000-0000-000000000103"),
                Name = "read",
                ComponentType = "DataSetSource",
                DataSetName = "sales",
                Stages = [new PipelineTransformConfiguration { ComputeTransformationId = StageTool }],
            },
        ];
        return night;
    }

    private async Task<Result> Admits(RunContentChange change)
    {
        var stored = new[] { Night(), Named(Child, "Child") };
        var pipelines = new Mock<IPipelineConfigurationProvider>();
        pipelines.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, int _, ConfigurationReadOptions _, CancellationToken _) =>
                Result<IPipelineImplementationConfiguration>.Succeeded(stored.Single(pipeline => pipeline.Id == id)));
        pipelines.Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string name, int _, ConfigurationReadOptions _, CancellationToken _) =>
                stored.FirstOrDefault(pipeline => string.Equals(pipeline.Name, name, StringComparison.Ordinal)) is { } found
                    ? Result<IPipelineImplementationConfiguration>.Succeeded(found)
                    : Result<IPipelineImplementationConfiguration>.NoValue());

        var transformations = new Mock<ITransformationConfigurationProvider>();
        transformations.Setup(t => t.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, int _, ConfigurationReadOptions _, CancellationToken _) =>
                Result<ITransformationImplementationConfiguration>.Succeeded(Filter(id, "Id > 0")));

        var sales = new GraphDataSetConfiguration { Id = Guid.CreateVersion7(), Name = "sales", Implementation = "Graph", FieldsOutComponent = "sales", FieldsOutOutput = "sales" };
        var component = new GraphDataSetComponentConfiguration { DataSetName = string.Empty };
        component.Stages.Add(new GraphDataSetStageConfiguration { ComputeTransformationId = ThroughDataSet });
        sales.Components.Add(component);
        var dataSets = new Mock<IDataSetConfigurationProvider>();
        dataSets.Setup(d => d.Get("sales", It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _dataSetFails
                ? Failure.From(new GenericMessage("the data set store refused the read"))
                : Result<IDataSetImplementationConfiguration>.Succeeded(sales));

        var grants = new Mock<IRunGrants>();
        grants.Setup(g => g.Read(Grant, It.IsAny<CancellationToken>())).ReturnsAsync(Result<RunGrant>.Succeeded(_grant));

        var services = new ServiceCollection()
            .AddSingleton(grants.Object)
            .AddSingleton(Mock.Of<IRoleGrants>())
            .AddSingleton(pipelines.Object)
            .AddSingleton<IPipelineContentForm>(new PipelineContentForm());
        services.AddSingleton<IPipelineClosures>(provider => new PipelineClosures(
            pipelines.Object, transformations.Object, provider.GetRequiredService<IPipelineContentForm>(), dataSets.Object));
        foreach (var kind in Kinds.Where(kind => !_missing.Contains(kind, StringComparer.Ordinal)))
            services.AddSingleton(Holders(kind));
        await using var built = services.BuildServiceProvider();
        var gate = new RunContentSaveGate(built.GetRequiredService<IServiceScopeFactory>(), _caller, TimeProvider.System);

        return await gate.Admits(change, TestContext.Current.CancellationToken);
    }

    // The one holder is a schedule with another person's grant.
    private IRunRightsHolders Holders(string kind)
    {
        var holders = new Mock<IRunRightsHolders>();
        holders.SetupGet(h => h.Kind).Returns(kind);
        holders.Setup(h => h.Holders(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _holdersFail
                ? Failure.From(new GenericMessage("the holder store refused the read"))
                : Result<IReadOnlyList<RunRightsHolder>>.Succeeded(string.Equals(kind, RunRightsHolderKinds.Schedule, StringComparison.Ordinal)
                    ? [new RunRightsHolder(kind, Guid.Parse("11040000-0000-0000-0000-000000000104"), RightsCaller.Tenant, "nightly", Nightly, Grant, [])]
                    : []));
        return holders.Object;
    }
}

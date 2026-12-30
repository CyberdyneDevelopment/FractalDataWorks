using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Transformations.Configuration;
using Fdw.Services.Abstractions;
using Fdw.Results;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions.Rights;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>FDW-11040: a save never puts another person's rights behind new content, and only a manager of an owning workspace changes a pipeline.</summary>
[Trait("Category", "Security")]
public sealed class RealMsSqlPipelineRightsTests(ScopedDomainsFixture fixture) : IClassFixture<ScopedDomainsFixture>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AChangeUnderAnotherPersonsGrantIsRefusedWithTheReasonAndNothingIsStored()
    {
        var (rig, name, id) = await Made();
        rig.ScheduleWithGrant(id, Guid.CreateVersion7(), DateTimeOffset.UtcNow.AddDays(1));

        var saved = await Change(rig, name, id);

        Refused(saved, 403).ShouldContain("nightly");
        (await rig.Stored(name, Cancel)).MaxParallelRuns.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADeleteUnderAnotherPersonsGrantIsRefusedAndThePipelineStays()
    {
        var (rig, name, id) = await Made();
        rig.ScheduleWithGrant(id, Guid.CreateVersion7(), DateTimeOffset.UtcNow.AddDays(1));

        Refused(await rig.Pipelines.Delete(name, Cancel), 403).ShouldContain("nightly");

        (await rig.Stored(name, Cancel)).Id.ShouldBe(id);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheGrantsPersonAndAnEndedGrantDoNotRefuseAChange()
    {
        var (rig, name, id) = await Made();
        rig.ScheduleWithGrant(id, rig.Person, DateTimeOffset.UtcNow.AddDays(1));
        rig.ScheduleWithGrant(id, Guid.CreateVersion7(), DateTimeOffset.UtcNow.AddDays(-1));

        Succeeds(await Change(rig, name, id));

        (await rig.Stored(name, Cancel)).MaxParallelRuns.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AChangeUnderRunRolesIsRefusedForACallerWithoutThemAndAllowedWithThem()
    {
        var (rig, name, id) = await Made();
        rig.WebhookWithRoles(id, rig.Tenant, "Loader");

        Refused(await Change(rig, name, id), 403).ShouldContain("on-arrival");

        rig.ActAs(rig.Person, ["Loader"], []);
        Succeeds(await Change(rig, name, id));
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AHolderOfAnotherTenantRefusesAsAReferenceWithoutItsName()
    {
        var (rig, name, id) = await Made();
        var holder = rig.WebhookWithRoles(id, Guid.CreateVersion7(), "Loader");
        rig.ActAs(rig.Person, ["Loader"], []);

        var detail = Refused(await Change(rig, name, id), 403);

        detail.ShouldContain(holder.Id.ToString("D"));
        detail.ShouldNotContain("on-arrival");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ASaveThatDoesNotChangeWhatARunDoesIsNotRefused()
    {
        var (rig, name, id) = await Made();
        rig.ScheduleWithGrant(id, Guid.CreateVersion7(), DateTimeOffset.UtcNow.AddDays(1));
        var described = Pipeline(id);
        described.Description = "Loads the warehouse";

        Succeeds(await rig.Pipelines.Update(described, "Pipeline", "Graph", name, Cancel));
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AManagerRemovesTheRightsAndTheRefusedSaveThenPasses()
    {
        var (rig, name, id) = await Made();
        var holder = rig.ScheduleWithGrant(id, Guid.CreateVersion7(), DateTimeOffset.UtcNow.AddDays(1));
        Refused(await Change(rig, name, id), 403).ShouldContain("nightly");

        Succeeds(await rig.Removal.Remove(RunRightsHolderKinds.Schedule, holder.Id, Cancel));

        rig.RightsRemoved.ShouldBe([holder.Id]);
        rig.Grants[holder.RunGrantId.ShouldNotBeNull()].IsRevoked.ShouldBeTrue();
        Succeeds(await Change(rig, name, id));
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APersonWhoManagesNoOwningWorkspaceRemovesNothing()
    {
        var (rig, _, id) = await Made();
        var holder = rig.ScheduleWithGrant(id, Guid.CreateVersion7(), DateTimeOffset.UtcNow.AddDays(1));
        rig.Manages = false;

        Refused(await rig.Removal.Remove(RunRightsHolderKinds.Schedule, holder.Id, Cancel), 403).ShouldContain("you manage no workspace");

        rig.RightsRemoved.ShouldBeEmpty();
        rig.Grants[holder.RunGrantId.ShouldNotBeNull()].IsRevoked.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APersonWhoManagesNoOwningWorkspaceNeitherChangesNorDeletesThePipeline()
    {
        var (rig, name, id) = await Made();
        rig.Manages = false;

        Refused(await Change(rig, name, id), 403).ShouldContain("right to manage pipelines");
        Refused(await rig.Pipelines.Delete(name, Cancel), 403).ShouldContain("right to manage pipelines");

        (await rig.Stored(name, Cancel)).MaxParallelRuns.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APersonWhoMayNotAddToTheWorkspaceMakesNoPipeline()
    {
        var rig = await PipelineRightsRig.Create(fixture);
        rig.MayAdd = false;
        var name = $"rights-{Guid.CreateVersion7():N}";

        Refused(await rig.Pipelines.Create(Pipeline(Guid.Empty), "Pipeline", "Graph", name, Cancel), 403).ShouldContain("may not add pipeline");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APipelineWithNoOwnerIsChangedByNobodyWhoManagesOnlyAWorkspace()
    {
        var (rig, name, id) = await Made();
        rig.IsOwned = false;

        Refused(await Change(rig, name, id), 403).ShouldContain("no owning workspace");
        rig.ActAs(rig.Person, [], ["workspaces:write"]);
        Refused(await Change(rig, name, id), 403).ShouldContain("no owning workspace");

        (await rig.Stored(name, Cancel)).MaxParallelRuns.ShouldBe(1);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATransformationAPipelineAppliesIsNotChangedOrDeletedUnderAnotherPersonsGrant(bool delete)
    {
        var (rig, _, pipeline) = await Made();
        var name = $"filter-{Guid.CreateVersion7():N}";
        Succeeds(await rig.Transformations.Create(Filter(Guid.Empty, "Id > 0"), "Transformation", FilterTransformationConfiguration.ImplementationName, name, Cancel));
        var read = await rig.Transformations.Get(name, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, Cancel);
        read.HasSucceeded(out var stored).ShouldBeTrue(read.CurrentMessage);
        var id = stored.ShouldNotBeNull().Id;
        rig.Applied.Add(id);
        var holder = rig.ScheduleWithGrant(pipeline, Guid.CreateVersion7(), DateTimeOffset.UtcNow.AddDays(1));

        Task<Result> Write() => delete
            ? rig.Transformations.Delete(name, Cancel)
            : rig.Transformations.Update(Filter(id, "Id > 1"), "Transformation", FilterTransformationConfiguration.ImplementationName, name, Cancel);

        var refused = await Write();
        Refused(refused, 403).ShouldContain("nightly");
        refused.Messages[^1].Code.ShouldBe("RUNRIGHTS-100020");

        // Without the holder the same write passes.
        rig.Held.Remove(holder);
        Succeeds(await Write());
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASaveNobodyCanJudgeIsRefusedAndNothingIsStored(bool missing)
    {
        var (rig, name, id) = await Made();
        if (missing)
            rig.MissingHolders = RunRightsHolderKinds.Webhook;
        else
            rig.HoldersFail = true;

        var saved = await Change(rig, name, id);

        saved.IsFailure.ShouldBeTrue("the write was not refused");
        ResultHttpStatusMapper.Map(saved, new DefaultHttpContext()).StatusCode.ShouldNotBe(409);
        (await rig.Stored(name, Cancel)).MaxParallelRuns.ShouldBe(1);
    }

    private static FilterTransformationConfiguration Filter(Guid id, string expression) => new() { Id = id, FilterExpression = expression };

    private static GraphPipelineConfiguration Pipeline(Guid id, int maxParallelRuns = 1)
        => new() { Id = id, IsEnabled = true, LinkCapacity = 1, MaxParallelRuns = maxParallelRuns, OverflowBehavior = "Refuse" };

    private static Task<Result> Change(PipelineRightsRig rig, string name, Guid id)
        => rig.Pipelines.Update(Pipeline(id, 2), "Pipeline", "Graph", name, Cancel);

    private static void Succeeds(Result result) => result.IsSuccess.ShouldBeTrue(result.CurrentMessage);

    // What the route that saves answers: the status, and the reason in the problem's detail.
    private static string Refused(Result result, int status)
    {
        result.IsFailure.ShouldBeTrue("the write was not refused");
        var (answered, problem) = ResultHttpStatusMapper.Map(result, new DefaultHttpContext());
        answered.ShouldBe(status, result.CurrentMessage);
        return problem.Detail.ShouldNotBeNull();
    }

    private async Task<(PipelineRightsRig Rig, string Name, Guid Id)> Made()
    {
        var rig = await PipelineRightsRig.Create(fixture);
        var name = $"rights-{Guid.CreateVersion7():N}";
        Succeeds(await rig.Pipelines.Create(Pipeline(Guid.Empty), "Pipeline", "Graph", name, Cancel));
        return (rig, name, (await rig.Stored(name, Cancel)).Id);
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>A provider limited to a tenant or an organization reads and writes inside it and nowhere else (FDW-10410).</summary>
public sealed class RealMsSqlScopedProviderTests(ScopedDomainsFixture fixture) : IClassFixture<ScopedDomainsFixture>
{
    private readonly Guid _tenant = Guid.CreateVersion7();
    private readonly Guid _sales = Guid.CreateVersion7();
    private readonly Guid _finance = Guid.CreateVersion7();

    [Theory]
    [InlineData("DataSet")]
    [InlineData("Pipeline")]
    [InlineData("Connection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnOrganizationsReadsAnswerItsMembersOnly(string kind)
    {
        var domain = await Domain(kind, _tenant);
        var inside = await domain.Make(_sales);
        var elsewhere = await domain.Make(_finance);
        var tenantWide = await domain.Make(null);
        var shared = await (await Domain(kind, PlatformTenants.DefaultTenant)).Make(null);
        Succeeds(await domain.Limit(Sales(PlatformMembers.LeftOut)));

        await Answers(domain, inside);
        await AnswersNot(domain, elsewhere, tenantWide, shared);
        var (ids, total) = await domain.List();
        ids.ShouldBe([inside.Id]);
        total.ShouldBe(1);
    }

    [Theory]
    [InlineData("DataSet")]
    [InlineData("Pipeline")]
    [InlineData("Connection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATenantsReadsAnswerItsMembersOnly(string kind)
    {
        var domain = await Domain(kind, _tenant);
        var ofAnOrganization = await domain.Make(_sales);
        var tenantWide = await domain.Make(null);
        var otherTenants = await (await Domain(kind, Guid.CreateVersion7())).Make(null);
        var shared = await (await Domain(kind, PlatformTenants.DefaultTenant)).Make(null);
        Succeeds(await domain.Limit(new TenantScope(_tenant, PlatformMembers.LeftOut)));

        await Answers(domain, ofAnOrganization, tenantWide);
        await AnswersNot(domain, otherTenants, shared);
        var (ids, total) = await domain.List();
        ids.ShouldBe([ofAnOrganization.Id, tenantWide.Id], ignoreOrder: true);
        total.ShouldBe(2);
    }

    [Theory]
    [InlineData("DataSet")]
    [InlineData("Pipeline")]
    [InlineData("Connection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task PlatformWideMembersAreReadWhenTheScopeIncludesThemAndAreNeverWritten(string kind)
    {
        var domain = await Domain(kind, _tenant);
        var inside = await domain.Make(_sales);
        var elsewhere = await domain.Make(_finance);
        var shared = await (await Domain(kind, PlatformTenants.DefaultTenant)).Make(null);
        Succeeds(await domain.Limit(Sales(PlatformMembers.Included)));

        await Answers(domain, inside, shared);
        await AnswersNot(domain, elsewhere);
        var (ids, _) = await domain.List();
        ids.ShouldContain(inside.Id);
        ids.ShouldContain(shared.Id);
        ids.ShouldNotContain(elsewhere.Id);

        await ChangesNothing(kind, () => domain.Update(shared.Id, shared.Name, null));
        await ChangesNothing(kind, () => domain.Update(shared.Id, shared.Name, _sales));
        await ChangesNothing(kind, () => domain.Delete(shared.Id));
        await ChangesNothing(kind, () => domain.Delete(shared.Name));
    }

    [Theory]
    [InlineData("DataSet")]
    [InlineData("Pipeline")]
    [InlineData("Connection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AWriteOfAMemberOutsideTheScopeChangesNothing(string kind)
    {
        var domain = await Domain(kind, _tenant);
        var elsewhere = await domain.Make(_finance);
        Succeeds(await domain.Limit(Sales(PlatformMembers.LeftOut)));

        await ChangesNothing(kind, () => domain.Update(elsewhere.Id, elsewhere.Name, _finance));
        await ChangesNothing(kind, () => domain.Update(elsewhere.Id, elsewhere.Name, _sales));
        await ChangesNothing(kind, () => domain.Update(elsewhere.Id, $"renamed-{Guid.CreateVersion7():N}", _sales));
        await ChangesNothing(kind, () => domain.Save(elsewhere.Name, null));
        await ChangesNothing(kind, () => domain.Create(elsewhere.Name, null));
        await ChangesNothing(kind, () => domain.Delete(elsewhere.Id));
        await ChangesNothing(kind, () => domain.Delete(elsewhere.Name));
    }

    [Theory]
    [InlineData("DataSet")]
    [InlineData("Pipeline")]
    [InlineData("Connection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AMemberIsMadeChangedAndDeletedInsideTheScope(string kind)
    {
        var domain = await Domain(kind, _tenant);
        Succeeds(await domain.Limit(Sales(PlatformMembers.LeftOut)));
        var name = $"made-{Guid.CreateVersion7():N}";

        Succeeds(await domain.Create(name, null));
        var made = (await domain.Find(name)).ShouldNotBeNull();
        (await Organization(kind, made)).ShouldBe(_sales);

        Succeeds(await domain.Update(made, name, _sales));
        (await domain.Find(name)).ShouldBe(made);

        Succeeds(await domain.Delete(name));
        (await domain.Find(name)).ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFailureRuleSwitchesAPipelineOffAndKeepsWhatItHolds()
    {
        fixture.RequireDatabase();
        var cancel = TestContext.Current.CancellationToken;
        var gateway = new SqlServerConfigurationGateway(await fixture.Store(), () => fixture.OpenIn(_tenant)) { ActiveTenant = _tenant };
        var pipelines = ScopedDomains.Pipelines(gateway, ScopedDomains.Answering<IConfigurationPlacement>(), ScopedDomains.Answering<IConfigurationAppLinks>());
        var name = $"rule-{Guid.CreateVersion7():N}";
        var made = new GraphPipelineConfiguration { IsEnabled = true, LinkCapacity = 1, MaxParallelRuns = 1, OverflowBehavior = "Refuse" };
        made.Parameters.Add(new PipelineParameterConfiguration { Name = "Which", ParameterType = "String" });
        Succeeds(await pipelines.Create(made, "Pipeline", "Graph", name, cancel));

        // Read as the failure rule reads it: without what other domains fill.
        var read = await pipelines.Get(name, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancel);
        read.HasSucceeded(out var found).ShouldBeTrue(read.CurrentMessage);
        var graph = found.ShouldBeOfType<GraphPipelineConfiguration>();
        var run = Guid.CreateVersion7();
        graph.IsEnabled = false;
        graph.DisabledByFailureRuleAt = DateTimeOffset.UtcNow;
        graph.DisabledByFailureRuleRunId = run;

        Succeeds(await pipelines.DisableByFailureRule(graph, cancel));

        var again = await pipelines.Get(name, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancel);
        again.HasSucceeded(out var stored).ShouldBeTrue(again.CurrentMessage);
        var off = stored.ShouldBeOfType<GraphPipelineConfiguration>();
        off.IsEnabled.ShouldBeFalse();
        off.DisabledByFailureRuleRunId.ShouldBe(run);
        off.Parameters.ShouldHaveSingleItem().Name.ShouldBe("Which");
    }

    [Theory]
    [InlineData("DataSet")]
    [InlineData("Pipeline")]
    [InlineData("Connection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AMemberThatStatesAnotherOrganizationIsNotMade(string kind)
    {
        var domain = await Domain(kind, _tenant);
        Succeeds(await domain.Limit(Sales(PlatformMembers.LeftOut)));

        await ChangesNothing(kind, () => domain.Create($"made-{Guid.CreateVersion7():N}", _finance));
        await ChangesNothing(kind, () => domain.Save($"made-{Guid.CreateVersion7():N}", _finance));
    }

    [Theory]
    [InlineData("DataSet")]
    [InlineData("Pipeline")]
    [InlineData("Connection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AMemberIsNotMadeForATenantTheCallerDoesNotActIn(string kind)
    {
        var domain = await Domain(kind, _tenant);
        Succeeds(await domain.Limit(new TenantScope(Guid.CreateVersion7(), PlatformMembers.LeftOut)));

        await ChangesNothing(kind, () => domain.Create($"made-{Guid.CreateVersion7():N}", null));
    }

    [Theory]
    [InlineData("DataSet")]
    [InlineData("Connection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnUpdateDoesNotTakeAMemberOutOfTheScope(string kind)
    {
        var domain = await Domain(kind, _tenant);
        var inside = await domain.Make(_sales);
        Succeeds(await domain.Limit(Sales(PlatformMembers.LeftOut)));

        await ChangesNothing(kind, () => domain.Update(inside.Id, inside.Name, _finance));
        await Answers(domain, inside);
    }

    private OrganizationScope Sales(PlatformMembers platformMembers) => new(_sales, platformMembers, null);

    private static async Task Answers(IScopedDomain domain, params (Guid Id, string Name)[] members)
    {
        foreach (var (id, name) in members)
        {
            (await domain.Find(name)).ShouldBe(id);
            (await domain.Find(id)).ShouldBe(id);
        }
    }

    private static async Task AnswersNot(IScopedDomain domain, params (Guid Id, string Name)[] members)
    {
        foreach (var (id, name) in members)
        {
            (await domain.Find(name)).ShouldBeNull();
            (await domain.Find(id)).ShouldBeNull();
        }
    }

    private Task ChangesNothing(string kind, Func<Task<Result>> write) => ScopedDomains.ChangesNothing(fixture, kind, write);

    private async Task<Guid?> Organization(string kind, Guid id)
        => (await fixture.Rows($"SELECT OrganizationId FROM {ScopedDomains.Tables(kind).Domain} WHERE Id = @id AND IsCurrent = 1 AND IsDeleted = 0", ("@id", id))).ShouldHaveSingleItem()["OrganizationId"] as Guid?;

    private Task<IScopedDomain> Domain(string kind, Guid tenant)
        => ScopedDomains.Of(fixture, kind, tenant, ScopedDomains.Answering<IConfigurationPlacement>(), ScopedDomains.Answering<IConfigurationAppLinks>());

    private static void Succeeds(Result result)
        => result.IsSuccess.ShouldBeTrue(string.Join(" | ", result.Messages.Select(message => message.Message)));
}

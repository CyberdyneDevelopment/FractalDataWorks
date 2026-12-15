using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Results;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Etl.Execution;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>The steps of TablesAPipelineCreates.feature: what the start of a run answers for a table the pipeline may create itself (FDW-7988).</summary>
[Binding]
internal sealed class TablesAPipelineCreatesSteps(TablesAPipelineCreatesScenario scenario)
{
    private const string Role = "DataEngineer";

    [Given("the run's roles carry {string}, {string} and {string}")]
    public void GivenTheRolesCarryThree(string first, string second, string third) => Carry(first, second, third);

    [Given("the run's roles carry {string} and {string}")]
    public void GivenTheRolesCarry(string first, string second) => Carry(first, second);

    [Given("the run's roles carry {string}")]
    public void GivenTheRolesCarryOne(string permission) => Carry(permission);

    // The store and the connection that serves it, both visible (FDW-8269: wherever the start reaches a store, it reaches the store's connection).
    [Given("the data store {string} is visible to the caller")]
    public void GivenTheStoreIsVisible(string store)
    {
        var connectionId = Guid.CreateVersion7();
        var connection = new Mock<IConnectionImplementationConfiguration>();
        connection.SetupProperty(c => c.Name, store + "Db");
        scenario.Connections.Setup(p => p.Get(connectionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(connection.Object));
        scenario.DataStores.Setup(p => p.GetReference(store, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreReference>.Success(new DataStoreReference(store, connectionId, false)));
    }

    [Given("the data store {string} is not visible to the caller")]
    public void GivenTheStoreIsNotVisible(string store)
        => scenario.DataStores.Setup(p => p.GetReference(store, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreReference>.Failure(Missing()));

    [Given("the table {string}.{string} of {string} is not recorded")]
    public void GivenTheTableIsNotRecorded(string path, string table, string store)
    {
        NotFoundByTheCaller(store, path, table);
        Judged(store, path, table, GenericResult<UnrecordedContainerStanding>.Success(UnrecordedContainerStanding.NotRecorded(path)));
    }

    [Given("the table {string}.{string} of {string} is recorded where the caller cannot see it")]
    public void GivenTheTableIsHidden(string path, string table, string store)
    {
        NotFoundByTheCaller(store, path, table);
        Judged(store, path, table, GenericResult<UnrecordedContainerStanding>.Success(UnrecordedContainerStanding.Refused(
            $"container '{table}' in path '{path}' of data store '{store}' is not visible to the caller")));
    }

    [Given("the table {string}.{string} of {string} is recorded and visible")]
    public void GivenTheTableIsRecordedAndVisible(string path, string table, string store)
        => scenario.DataStores.Setup(p => p.Get(store, path, table, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataContainer>.Success(Mock.Of<IDataContainer>()));

    [Given("the setting refuses tables that are not recorded")]
    public void GivenTheSettingRefuses()
    {
        NotFoundByTheCaller("Feeds", "tmp", "orders");
        Judged("Feeds", "tmp", "orders", GenericResult<UnrecordedContainerStanding>.Success(UnrecordedContainerStanding.Refused(
            "container 'orders' in path 'tmp' of data store 'Feeds' is not visible to the caller, and the setting 'UnrecordedContainersInRuns' keeps a run to recorded containers")));
    }

    [Given("the path {string} of {string} is not visible to the caller")]
    public void GivenThePathIsNotVisible(string path, string store)
    {
        NotFoundByTheCaller(store, path, "orders");
        Judged(store, path, "orders", GenericResult<UnrecordedContainerStanding>.Success(UnrecordedContainerStanding.Refused(
            $"path '{path}' of data store '{store}' is not visible to the caller")));
    }

    [Given("the judgment of the table {string}.{string} of {string} breaks")]
    public void GivenTheJudgmentBreaks(string path, string table, string store)
    {
        NotFoundByTheCaller(store, path, table);
        Judged(store, path, table, GenericResult<UnrecordedContainerStanding>.Failure(new GenericMessage("the judgment broke")));
    }

    [When("a run that writes the table {string}.{string} of {string} is started")]
    public async Task WhenARunIsStarted(string path, string table, string store)
    {
        var reach = new PipelineReach("Landing", [], [new ReachedContainer(store, path, table, true)]) { PipelineId = Guid.CreateVersion7() };
        var authority = new PipelineRunAuthority(
            scenario.Grants.Object, scenario.DataSets.Object, scenario.Connections.Object, scenario.DataStores.Object, scenario.Judgment.Object,
            scenario.Nesting.Object, scenario.RunWrites.Object, Mock.Of<ITenantProvider>(), new AuthenticationContextAccessor());

        // Started from a step of a running pipeline: the start must still read nothing through that run's held tables.
        using (RunContainers.Open(Guid.NewGuid()))
        {
            scenario.Answer = await authority.Authorize(Caller(), reach, [Role], NullLogger.Instance, TestContext.Current.CancellationToken);
        }
    }

    [Then("the start is accepted")]
    public void ThenTheStartIsAccepted()
    {
        var answer = scenario.Answer.ShouldNotBeNull();
        answer.IsSuccess.ShouldBeTrue(answer.CurrentMessage);
    }

    [Then("the start asked no running pipeline's held tables for it")]
    public void ThenNoHeldTablesWereAsked() => scenario.ReadsOutsideARun.ShouldAllBe(outside => outside);

    [Then("the start is refused saying {string}")]
    public void ThenTheStartIsRefused(string words)
    {
        var answer = scenario.Answer.ShouldNotBeNull();
        answer.IsFailure.ShouldBeTrue();
        answer.Code.ShouldBeSameAs(EtlResultCodes.ByName("PipelineRunRefused"));
        string.Join(" | ", answer.Messages.Select(message => message.Message)).ShouldContain(words);
    }

    [Then("the start fails with {string} and is not a refusal")]
    public void ThenTheStartFails(string words)
    {
        var answer = scenario.Answer.ShouldNotBeNull();
        answer.IsFailure.ShouldBeTrue();
        answer.Code.ShouldNotBeSameAs(EtlResultCodes.ByName("PipelineRunRefused"));
        answer.CurrentMessage.ShouldNotBeNull().ShouldContain(words);
    }

    [Then("no table was judged")]
    public void ThenNoTableWasJudged() => scenario.Judgment.Invocations.Count.ShouldBe(0);

    private void Carry(params string[] permissions)
        => scenario.Grants.Setup(g => g.Get(It.IsAny<System.Collections.Generic.IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<System.Collections.Generic.IReadOnlyCollection<string>>.Success(permissions));

    private void NotFoundByTheCaller(string store, string path, string table)
        => scenario.DataStores.Setup(p => p.Get(store, path, table, It.IsAny<CancellationToken>()))
            .Callback(() => scenario.ReadsOutsideARun.Add(RunContainers.Current is null))
            .ReturnsAsync(GenericResult<IDataContainer>.Failure(Missing()));

    private void Judged(string store, string path, string table, IGenericResult<UnrecordedContainerStanding> answer)
        => scenario.Judgment.Setup(j => j.Judge(store, path, table, It.IsAny<CancellationToken>()))
            .Callback(() => scenario.ReadsOutsideARun.Add(RunContainers.Current is null))
            .ReturnsAsync(answer);

    // How the data store provider says a store or container is not there for the caller: a failure in the Missing category.
    private static GenericMessage Missing() => new(MessageSeverity.Error, "not there for this caller", "DATA-31100");

    private static IAuthenticationContext Caller()
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.ActiveTenantId).Returns(Guid.Parse("11111111-1111-1111-1111-111111111111"));
        caller.SetupGet(c => c.Roles).Returns([Role]);
        caller.SetupGet(c => c.UserId).Returns("22222222-2222-2222-2222-222222222222");
        return caller.Object;
    }
}

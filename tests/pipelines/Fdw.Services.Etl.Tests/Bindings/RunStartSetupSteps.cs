using System;
using System.Collections.Generic;
using System.Threading;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Moq;
using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of PipelineRunStarts.feature that set up the pipeline, the chain above the start, the host and the calls the starter makes (FDW-1381).
/// They replace xUnit cases this project held for the starter (FDW-9523).
/// </summary>
[Binding]
internal sealed class RunStartSetupSteps(RunStarterScenario scenario)
{
    [Given("the run starter's host keeps its runs in the operational store {string}")]
    public void TheHostKeepsItsRunsIn(string store) => scenario.PipelineRuns.OperationalConnection = store;

    [Given("the run starter's host states no operational store")]
    public void TheHostStatesNoOperationalStore() => scenario.PipelineRuns.OperationalConnection = null;

    [Given("the run starter's host has no completion signaler")]
    public void TheHostHasNoSignaler() => scenario.HasSignaler = false;

    [Given("the pipeline {string} declares no parameters")]
    public void ThePipelineDeclaresNoParameters(string pipeline) => scenario.PipelineIs(Pipeline(pipeline, null, []));

    [Given("the pipeline {string} is owned by the organization {string} and declares no parameters")]
    public void ThePipelineIsOwnedBy(string pipeline, string organization) => scenario.PipelineIs(Pipeline(pipeline, Guid.Parse(organization), []));

    [Given("the pipeline {string} declares the parameter {string} of the type {string}")]
    public void ThePipelineDeclaresTheParameter(string pipeline, string parameter, string type)
        => scenario.PipelineIs(Pipeline(pipeline, null, [new PipelineParameterConfiguration { Name = parameter, ParameterType = type, IsRequired = false }]));

    [Given("the pipeline {string} declares the required parameter {string} of the type {string}")]
    public void ThePipelineDeclaresTheRequiredParameter(string pipeline, string parameter, string type)
        => scenario.PipelineIs(Pipeline(pipeline, null, [new PipelineParameterConfiguration { Name = parameter, ParameterType = type, IsRequired = true }]));

    [Given("the pipeline {string} declares the parameter {string} of the type {string} with the default {string}")]
    public void ThePipelineDeclaresTheParameterWithTheDefault(string pipeline, string parameter, string type, string value)
        => scenario.PipelineIs(Pipeline(pipeline, null, [new PipelineParameterConfiguration { Name = parameter, ParameterType = type, DefaultText = value }]));

    [Given("the pipeline {string} requires approval to run")]
    public void ThePipelineRequiresApproval(string pipeline)
        => scenario.PipelineIs(new GraphPipelineConfiguration { Id = RunStarterScenario.PipelineIdentity, Name = pipeline, RequireApprovalToRun = true });

    [Given("no pipeline {string} is found")]
    public void NoPipelineIsFound(string pipeline) => scenario.ReadOfAnswers(pipeline, GenericResult<IPipelineImplementationConfiguration>.Success(null!));

    [Given("the read of the pipeline {string} fails with the code {string} and the text {string}")]
    public void TheReadFails(string pipeline, string code, string text)
        => scenario.ReadOfAnswers(pipeline, GenericResult<IPipelineImplementationConfiguration>.Failure(new GenericMessage(MessageSeverity.Error, text, code)));

    [Given("the run that starts it is itself a run of {string}")]
    public void TheRunThatStartsItIsARunOf(string pipeline) => scenario.Above(RunStarterScenario.Parent, null, pipeline);

    [Given("the run that starts it is a run of {string} under a run of {string}")]
    public void TheRunThatStartsItIsUnderARunOf(string pipeline, string above)
    {
        scenario.Above(RunStarterScenario.Parent, RunStarterScenario.Grandparent, pipeline);
        scenario.Above(RunStarterScenario.Grandparent, null, above);
    }

    [Given("the run that starts it is a run of {string} under an item that is not a pipeline run")]
    public void TheRunThatStartsItIsUnderAnItem(string pipeline)
    {
        scenario.Above(RunStarterScenario.Parent, RunStarterScenario.Node, pipeline);
        scenario.ItemIs(RunStarterScenario.Node, null, new Dictionary<string, object?>(StringComparer.Ordinal));
    }

    [Given("the most runs a chain may hold is {int}")]
    public void TheMostRunsAChainMayHoldIs(int maximum) => scenario.ChainLimit(maximum);

    [Given("the queue is full: {string}")]
    public void TheQueueIsFull(string reason) => scenario.QueueAnswers(PipelineEnqueueResult.Full(reason));

    [Given("the queue stops runs: {string}")]
    public void TheQueueStopsRuns(string reason) => scenario.QueueAnswers(PipelineEnqueueResult.Stopped(reason));

    [Given("every write of the run starter fails with {string}")]
    public void EveryWriteFails(string reason) => scenario.WritesAnswer(GenericResult<int>.Failure(new GenericMessage(reason)));

    [Given("the run starter's host reads offers that must never be asked")]
    public void TheHostReadsOffersNeverAsked() => scenario.Offers = new Mock<IPipelineOffers>(MockBehavior.Strict);

    [Given("the run starter's host reads offers that do not offer the pipeline")]
    public void TheHostReadsOffersThatDoNotOffer()
    {
        scenario.Offers = new Mock<IPipelineOffers>();
        OffersAnswer(GenericResult<bool>.Success(false));
    }

    [When("the offers come to offer the pipeline")]
    public void TheOffersComeToOffer() => OffersAnswer(GenericResult<bool>.Success(true));

    [Given("the run starter's host reads offers that cannot be read: {string}")]
    public void TheHostReadsOffersThatCannotBeRead(string reason)
    {
        scenario.Offers = new Mock<IPipelineOffers>();
        scenario.Offers
            .Setup(o => o.IsOffered(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<bool>.Failure(new GenericMessage(reason)));
    }

    private void OffersAnswer(IGenericResult<bool> answer)
        => scenario.Offers!
            .Setup(o => o.IsOffered(RunStarterScenario.PipelineIdentity, It.IsAny<Guid?>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(answer);

    private static GraphPipelineConfiguration Pipeline(string name, Guid? organization, IReadOnlyList<PipelineParameterConfiguration> declared)
        => new() { Id = RunStarterScenario.PipelineIdentity, Name = name, OrganizationId = organization, Parameters = [.. declared] };
}

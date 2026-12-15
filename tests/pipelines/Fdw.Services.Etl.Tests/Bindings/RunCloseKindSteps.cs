using System;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Execution;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of RunCloseKinds.feature (FDW-9496): the options of <see cref="PipelineRunOutcomes"/>, and the code <see cref="PipelineRequestProcessor"/> closes a run with when
/// the read of its pipeline gave no pipeline.
/// </summary>
[Binding]
internal sealed class RunCloseKindSteps
{
    private IPipelineRunOutcome? _kind;
    private IGenericResult<IEtlPipeline>? _read;
    private string? _closesWith;

    private IPipelineRunOutcome Kind() => Assert.IsAssignableFrom<IPipelineRunOutcome>(_kind);

    [When("the close kind {string} is read")]
    public void TheCloseKindIsRead(string kind) =>
        _kind = Assert.Single(PipelineRunOutcomes.All(), option => string.Equals(option.Name, kind, StringComparison.Ordinal));

    [When("the close kinds are read")]
    public static void TheCloseKindsAreRead()
    {
        // The kinds are the options of the collection, read where they are checked.
    }

    [Then("it closes the run as {string}, which does succeed")]
    public void ItClosesAsASuccess(string state)
    {
        Assert.Equal(state, Kind().ClosesIn.Name);
        Assert.True(Kind().Succeeded);
    }

    [Then("it closes the run as {string}, which does not succeed")]
    public void ItClosesAsNoSuccess(string state)
    {
        Assert.Equal(state, Kind().ClosesIn.Name);
        Assert.False(Kind().Succeeded);
    }

    [Then("an evaluation can count it")]
    public void AnEvaluationCanCountIt() => Assert.True(Kind().IsCounted);

    [Then("an evaluation cannot count it")]
    public void AnEvaluationCannotCountIt() => Assert.False(Kind().IsCounted);

    [Then("the kinds an evaluation can count are {string}")]
    public static void TheCountedKindsAre(string kinds) =>
        Assert.Equal(
            kinds.Split(", ").OrderBy(kind => kind, StringComparer.Ordinal),
            PipelineRunOutcomes.All().Where(option => option.IsCounted).Select(option => option.Name).OrderBy(kind => kind, StringComparer.Ordinal));

    [Given("the read of the run's pipeline found no pipeline")]
    public void TheReadFoundNoPipeline() => _read = GenericResult<IEtlPipeline>.Success(null!);

    [Given("the read of the run's pipeline failed with a coded message")]
    public void TheReadFailed() =>
        _read = GenericResult<IEtlPipeline>.Failure(RunEvaluationLog.ReportFailed(NullLogger.Instance, "Orders", "the configuration store could not be reached"));

    [When("the code the run closes with is taken")]
    public void TheCodeIsTaken() => _closesWith = PipelineRequestProcessor.CodeOfPipelineNotRead(Assert.IsAssignableFrom<IGenericResult<IEtlPipeline>>(_read));

    [Then("the run closes with the code {string}")]
    public void TheRunClosesWith(string code) => Assert.Equal(code, _closesWith);

    [Then("the run closes with the code of that message")]
    public void TheRunClosesWithThatCode() =>
        Assert.Equal(Assert.IsType<FailureMessage>(Assert.IsAssignableFrom<IGenericResult<IEtlPipeline>>(_read).FirstFailureMessage()).Code, _closesWith);

    [Then("the run does not close with the code {string}")]
    public void TheRunDoesNotCloseWith(string code) => Assert.NotEqual(code, _closesWith);
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Quality.Checks;
using Reqnroll;
using Xunit;

namespace Fdw.Web.Api.Tests.Endpoints.Quality;

/// <summary>
/// The steps of EvaluationRunTargets.feature (FDW-9867): which evaluations a run covers and on which data sets, read through the real <see cref="QualityChecks"/>.
/// </summary>
[Binding]
internal sealed class EvaluationRunTargetSteps
{
    private readonly QualityEvaluationWorld _world;
    private IGenericResult<IReadOnlyList<QualityCheckTarget>>? _answer;

    /// <summary>Initializes a new instance of the <see cref="EvaluationRunTargetSteps"/> class.</summary>
    /// <param name="world">The scenario's evaluations.</param>
    public EvaluationRunTargetSteps(QualityEvaluationWorld world) => _world = world;

    [Given("the {string} evaluation {string} with the settings {string}, attached to nothing")]
    public void TheUnattachedEvaluation(string typeName, string name, string settings) => _world.Store(typeName, name, settings);

    [Given("the evaluation {string} of the type {string}, which does not check a data set")]
    public void TheEvaluationOfAnotherType(string name, string typeName) => _world.StoreOfAnotherType(typeName, name);

    [Given("{string} is attached to {string}")]
    public void IsAttachedTo(string evaluation, string dataSet) => _world.Attach(evaluation, dataSet);

    [Given("the data set {string} is removed")]
    public void TheDataSetIsRemoved(string dataSet) => _world.RemoveDataSet(dataSet);

    [When("the run of {string} is asked for")]
    public async Task TheRunOfAnEvaluation(string name) =>
        _answer = await _world.Checks.OfEvaluation(_world.Evaluation(name).Id, TestContext.Current.CancellationToken);

    [When("the run of an evaluation that is not stored is asked for")]
    public async Task TheRunOfAnEvaluationNotStored() => _answer = await _world.Checks.OfEvaluation(Guid.NewGuid(), TestContext.Current.CancellationToken);

    [When("the run of the data set {string} is asked for")]
    public async Task TheRunOfADataSet(string dataSet) => _answer = await _world.Checks.OnDataSet(_world.DataSetId(dataSet), TestContext.Current.CancellationToken);

    [When("the run of a data set that is not stored is asked for")]
    public async Task TheRunOfADataSetNotStored() => _answer = await _world.Checks.OnDataSet(Guid.NewGuid(), TestContext.Current.CancellationToken);

    [When("every check is counted")]
    public async Task EveryCheckIsCounted() => _answer = await _world.Checks.Every(TestContext.Current.CancellationToken);

    [Then("the checks are:")]
    public void TheChecksAre(DataTable expected)
    {
        var answer = Assert.IsAssignableFrom<IGenericResult<IReadOnlyList<QualityCheckTarget>>>(_answer);
        Assert.True(answer.IsSuccess, answer.CurrentMessage);
        Assert.Equal(
            expected.Rows.Select(row => (row["evaluation"], row["data set"])).OrderBy(pair => pair.Item1, StringComparer.Ordinal).ThenBy(pair => pair.Item2, StringComparer.Ordinal),
            Assert.IsAssignableFrom<IReadOnlyList<QualityCheckTarget>>(answer.Value)
                .Select(target => (target.Configuration.Name, target.DataSetName))
                .OrderBy(pair => pair.Name, StringComparer.Ordinal).ThenBy(pair => pair.DataSetName, StringComparer.Ordinal));
    }

    [Then("the run is refused with the code {string}")]
    public void TheRunIsRefused(string code)
    {
        var answer = Assert.IsAssignableFrom<IGenericResult<IReadOnlyList<QualityCheckTarget>>>(_answer);
        Assert.True(answer.IsFailure);
        Assert.Equal(code, answer.FirstFailureMessage()?.Code);
    }
}

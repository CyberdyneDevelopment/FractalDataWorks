using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Results;
using Fdw.Services.Quality.Checks;
using Fdw.Services.Quality.Endpoints;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Web.Api.Tests.Endpoints.Quality;

/// <summary>
/// The steps of EvaluationRunRecords.feature (FDW-9497, FDW-9867): a run of a data set's evaluations through <see cref="EvaluationRuns.CheckAndRecord"/>, the row it
/// keeps of each verdict, the policies the evaluations' own rules fire, and the reads a run makes first (<see cref="EvaluationRunTarget"/>).
/// </summary>
[Binding]
internal sealed class EvaluationRunRecordSteps
{
    private const string NameField = "Name";

    private readonly QualityEvaluationWorld _world;
    private Result? _answer;
    private IReadOnlyList<EvaluationRunResultResponse>? _answers;
    private Mock<IDataGateway>? _reads;
    private Result<IReadOnlyList<Dictionary<string, object>>>? _rows;

    /// <summary>Initializes a new instance of the <see cref="EvaluationRunRecordSteps"/> class.</summary>
    /// <param name="world">The scenario's evaluations.</param>
    public EvaluationRunRecordSteps(QualityEvaluationWorld world) => _world = world;

    [Given("the stored data set {string}")]
    public void TheStoredDataSet(string name) => _world.StoreDataSet(name);

    [Given("the host keeps the executions in the store {string}")]
    public void TheHostKeepsTheExecutions(string store) => _world.ExecutionStore = store;

    [Given("the host states no store for the executions")]
    public void TheHostStatesNoStore() => _world.ExecutionStore = null;

    [Given("the store refuses every write")]
    public void TheStoreRefusesEveryWrite() => _world.WritesRefused = true;

    [Given("the {string} evaluation {string} on {string} with the settings {string}")]
    public void TheEvaluation(string typeName, string name, string dataSet, string settings)
    {
        _world.Store(typeName, name, settings);
        _world.Attach(name, dataSet);
    }

    [Given("the Notify policy {string}")]
    public void TheNotifyPolicy(string name) => _world.StorePolicy(name);

    [Given("the rule {string} fires {string} when {string} is at least {int}")]
    public void TheRuleFires(string rule, string policy, string field, int atLeast) => _world.Fires(rule, policy, field, atLeast);

    [When("the evaluations of {string} check the names {string}")]
    public async Task TheEvaluationsCheck(string dataSet, string names)
    {
        var dataSetId = _world.DataSetId(dataSet);
        var targets = await _world.Checks.OnDataSet(dataSetId, TestContext.Current.CancellationToken);
        Assert.True(targets.IsSuccess, targets.CurrentMessage);

        var ran = await EvaluationRuns.CheckAndRecord(
            _world.Checks,
            _world.Gateway(),
            _world.ExecutionStore,
            _world.Read(dataSetId, dataSet, NameField, QualityEvaluationWorld.Values(names)),
            targets.ShouldHaveSucceeded(),
            NullLogger<EvaluationRunRecordSteps>.Instance,
            TestContext.Current.CancellationToken);
        _answer = ran.WithoutValue();
        _answers = ran.HasSucceeded(out var answers) ? answers : null;
    }

    [Then("the check of {string} answered {string} with {int} failure(s) of {int} rows")]
    public void TheCheckAnswered(string evaluation, string status, int failures, int rows)
    {
        var answer = Assert.Single(
            Assert.IsAssignableFrom<IReadOnlyList<EvaluationRunResultResponse>>(_answers), answered => answered.EvaluationId == _world.Evaluation(evaluation).Id);
        Assert.Equal((status, failures, rows), (answer.Status, answer.FailureCount, answer.TotalCount));
    }

    [Then("one execution was written to the store {string}, path {string}, container {string}")]
    public void OneExecutionWasWritten(string store, string path, string container)
    {
        var written = Assert.Single(_world.Written);
        Assert.Equal(new DataStoreTarget(store, path, container), written.Target);
        Assert.IsType<InsertCommand<EvaluationRunRecord>>(written.Command);
    }

    [Then("the execution states the evaluation {string}, the type {string}, the severity {string}, the data set {string} and the field {string}")]
    public void TheExecutionStatesTheEvaluation(string evaluation, string type, string severity, string dataSet, string field)
    {
        var record = Execution();
        Assert.Equal(
            (_world.Evaluation(evaluation).Id, type, severity, dataSet, (string?)field, _world.TenantId),
            (record.EvaluationId, record.EvaluationType, record.Severity, record.DataSetName, record.FieldName, record.TenantId));
    }

    [Then("the execution states the outcome {string} with {int} passed, {int} failed and {int} skipped, and no error")]
    public void TheExecutionStatesTheOutcome(string outcome, int passed, int failed, int skipped)
    {
        var record = Execution();
        Assert.Equal((outcome, passed, failed, skipped), (record.Outcome, record.PassCount, record.FailCount, record.SkipCount));
        Assert.Null(record.ErrorMessage);
    }

    [Then("the execution states the outcome {string} with {int} passed, {int} failed and {int} skipped, and the error {string}")]
    public void TheExecutionStatesTheOutcomeAndTheError(string outcome, int passed, int failed, int skipped, string error)
    {
        var record = Execution();
        Assert.Equal((outcome, passed, failed, skipped, (string?)error), (record.Outcome, record.PassCount, record.FailCount, record.SkipCount, record.ErrorMessage));
    }

    [Then("the policy {string} acted once, on the read of {string}")]
    public void ThePolicyActed(string policy, string dataSet)
    {
        var acted = Assert.Single(_world.Acted);
        Assert.Equal(_world.PolicyId(policy), acted.PolicyId);
        Assert.Equal((_world.DataSetId(dataSet), dataSet), (acted.Firing.Subject.SubjectId, acted.Firing.Subject.Name));
    }

    [Then("no policy acted")]
    public void NoPolicyActed() => Assert.Empty(_world.Acted);

    [Then("no execution was written")]
    public void NoExecutionWasWritten() => Assert.Empty(_world.Written);

    [Then("the check is refused with the code {string}")]
    public void TheCheckIsRefused(string code)
    {
        var answer = Assert.IsAssignableFrom<Result>(_answer);
        Assert.True(answer.IsFailure);
        Assert.Equal(code, answer.FirstFailureMessage()?.Code);
    }

    [When("the tenant of a caller with no active tenant is read")]
    public void TheTenantOfACallerWithNoTenantIsRead() =>
        _answer = EvaluationRuns.CallerTenant(new ClaimsPrincipal(new ClaimsIdentity()), NullLogger<EvaluationRunRecordSteps>.Instance).WithoutValue();

    [Given("the gateway refuses the read of {string} because the store {string} is the host's own")]
    public void TheGatewayRefusesTheRead(string dataSet, string store)
    {
        _reads = new Mock<IDataGateway>();
        _reads
            .Setup(g => g.Execute<IEnumerable<Dictionary<string, object>>>(It.IsAny<IDataCommand>(), It.IsAny<DataSetTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(
                DataServiceResultCodes.ByName("HostDeclaredStoreRefused"),
                ResultDetails.Create("dataStore", store, "container", dataSet)));
    }

    [Given("the gateway reads the names {string} from {string}")]
    public void TheGatewayReadsTheNames(string names, string dataSet)
    {
        _reads = new Mock<IDataGateway>();
        _reads
            .Setup(g => g.Execute<IEnumerable<Dictionary<string, object>>>(It.IsAny<IDataCommand>(), new DataSetTarget(dataSet), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<Dictionary<string, object>>>.Succeeded(
                [.. QualityEvaluationWorld.Values(names).Select(name => new Dictionary<string, object>(StringComparer.Ordinal) { [NameField] = Assert.IsType<string>(name) })]));
    }

    [When("the rows of {string} are read for a check")]
    public async Task TheRowsAreRead(string dataSet) =>
        _rows = await EvaluationRunTarget.ReadRows(Assert.IsType<Mock<IDataGateway>>(_reads).Object, dataSet, NullLogger<EvaluationRunRecordSteps>.Instance, TestContext.Current.CancellationToken);

    [Then("the read fails and answers {int} with a reason that states {string}")]
    public void TheReadFails(int status, string reason)
    {
        var rows = Assert.IsAssignableFrom<Result<IReadOnlyList<Dictionary<string, object>>>>(_rows);
        Assert.True(rows.IsFailure);
        var (answered, problem) = ResultHttpStatusMapper.Map(rows.WithoutValue(), new DefaultHttpContext());
        Assert.Equal(status, answered);
        Assert.Contains(reason, problem.Detail, StringComparison.Ordinal);
    }

    [Then("the gateway was asked once for the data set {string}")]
    public void TheGatewayWasAskedOnce(string dataSet) =>
        Assert.IsType<Mock<IDataGateway>>(_reads).Verify(
            g => g.Execute<IEnumerable<Dictionary<string, object>>>(It.IsAny<IDataCommand>(), new DataSetTarget(dataSet), It.IsAny<CancellationToken>()),
            Times.Once);

    [Then("the read carries {int} rows")]
    public void TheReadCarries(int count)
    {
        var rows = Assert.IsAssignableFrom<Result<IReadOnlyList<Dictionary<string, object>>>>(_rows);
        Assert.True(rows.IsSuccess, rows.CurrentMessage);
        Assert.Equal(count, Assert.IsAssignableFrom<IReadOnlyList<Dictionary<string, object>>>(rows.ShouldHaveSucceeded()).Count);
    }

    private EvaluationRunRecord Execution() =>
        Assert.Single(_world.Written.Select(written => Assert.IsType<InsertCommand<EvaluationRunRecord>>(written.Command).Data.Single()));
}

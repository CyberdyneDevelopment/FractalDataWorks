using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Quality.Evaluations;
using Reqnroll;
using Xunit;

namespace Fdw.Web.Api.Tests.Endpoints.Quality;

/// <summary>
/// The steps of QualityEvaluationChecks.feature (FDW-9497, FDW-9867): the nine Quality evaluation types as a host reads them, the verdict each type's real evaluator gives over
/// a read of a data set, and the refusals of a body and of each type's real factory.
/// </summary>
[Binding]
internal sealed class QualityEvaluationCheckSteps
{
    private const string Severity = "Warning";

    private readonly QualityEvaluationWorld _world;
    private string _typeName = string.Empty;
    private string _severity = string.Empty;
    private string _settings = string.Empty;
    private Result? _built;
    private QualityVerdict? _verdict;
    private DataSetRead? _read;
    private IReadOnlyList<IQualityEvaluationType>? _types;

    /// <summary>Initializes a new instance of the <see cref="QualityEvaluationCheckSteps"/> class.</summary>
    /// <param name="world">The scenario's evaluations.</param>
    public QualityEvaluationCheckSteps(QualityEvaluationWorld world) => _world = world;

    private QualityVerdict Verdict() => Assert.IsType<QualityVerdict>(_verdict);

    [When("the Quality evaluation types are read")]
    public void TheTypesAreRead() => _types = [.. EvaluationTypes.All().Values.OfType<IQualityEvaluationType>().OrderBy(type => type.Name, StringComparer.Ordinal)];

    [Then("they are these, each judging {string} and attaching only at {string}:")]
    public void TheyAreThese(string subject, string kind, DataTable types)
    {
        var read = Assert.IsAssignableFrom<IReadOnlyList<IQualityEvaluationType>>(_types);
        Assert.Equal(
            types.Rows.Select(row => (row["type"], row["settings"])),
            read.Select(type => (type.Name, string.Join(", ", type.ConfigurationFields.Skip(1).Select(field => field.Name)))));
        Assert.All(read, type =>
        {
            Assert.Equal(subject, Assert.Single(type.Judges).Name);
            Assert.Equal(kind, Assert.Single(EvaluationSubjectKinds.All(), type.CanAttachAt).Name);
        });
    }

    [Then("every one of them states the required setting {string}, with the choices {string}")]
    public void EveryOneStatesTheSetting(string setting, string choices) =>
        Assert.All(Assert.IsAssignableFrom<IReadOnlyList<IQualityEvaluationType>>(_types), type =>
        {
            var field = Assert.Single(type.ConfigurationFields, field => string.Equals(field.Name, setting, StringComparison.Ordinal));
            Assert.True(field.IsRequired);
            Assert.Equal(choices.Split(", "), field.Choices);
        });

    [Given("a {string} evaluation with the settings {string}")]
    public void AnEvaluation(string typeName, string settings) => AnEvaluationOfTheSeverity(typeName, Severity, settings);

    [Given("a {string} evaluation of the severity {string} with the settings {string}")]
    public void AnEvaluationOfTheSeverity(string typeName, string severity, string settings) => (_typeName, _severity, _settings) = (typeName, severity, settings);

    [When("the evaluation is built")]
    public async Task TheEvaluationIsBuilt()
    {
        var built = Build();
        _built = !built.HasSucceeded(out var builtValue) || builtValue is not { } configuration
            ? built.WithoutValue()
            : (await _world.Evaluators.Get(configuration, TestContext.Current.CancellationToken)).WithoutValue();
    }

    [When("it checks the values {string} of the field {string}")]
    public async Task ItChecks(string values, string field)
    {
        var configured = Build();
        Assert.True(configured.IsSuccess, configured.CurrentMessage);
        var built = await _world.Evaluators.Get(Assert.IsAssignableFrom<IQualityEvaluationConfiguration>(configured.ShouldHaveSucceeded()), TestContext.Current.CancellationToken);
        Assert.True(built.IsSuccess, built.CurrentMessage);
        _read = _world.Read(Guid.NewGuid(), "Teams", field, QualityEvaluationWorld.Values(values));
        _verdict = Assert.IsAssignableFrom<IQualityEvaluator>(built.ShouldHaveSucceeded()).Check(_read);
    }

    [Then("the check is {string} with {int} passed, {int} failed and {int} skipped")]
    public void TheCheckIs(string outcome, int passed, int failed, int skipped)
    {
        var verdict = Verdict();
        Assert.Equal((outcome, passed, failed, skipped), (verdict.Outcome.Name, verdict.PassCount, verdict.FailCount, verdict.SkipCount));
    }

    [Then("it measured {string} as {double} over {int} rows")]
    public void ItMeasured(string fact, double value, int rows)
    {
        var measured = Verdict().Measurement;
        Assert.True(measured.IsJudged);
        Assert.Equal(value, Convert.ToDouble(measured.Values[fact], CultureInfo.InvariantCulture));
        Assert.Equal(rows, Convert.ToInt32(measured.Values[QualityFacts.RowCount], CultureInfo.InvariantCulture));
    }

    [Then("it was not judged because {string}")]
    public void ItWasNotJudged(string reason)
    {
        var measured = Verdict().Measurement;
        Assert.False(measured.IsJudged);
        Assert.Equal(reason, Assert.IsAssignableFrom<INotJudgedReason>(measured.NotJudged).Name);
    }

    [Then("it is refused with the code {string}")]
    public void ItIsRefused(string code)
    {
        var built = Assert.IsAssignableFrom<Result>(_built);
        Assert.True(built.IsFailure);
        Assert.Equal(code, built.FirstFailureMessage()?.Code);
    }

    private Result<IEvaluationImplementationConfiguration> Build() =>
        QualityEvaluationWorld.Build(_typeName, Guid.NewGuid(), $"{_typeName} check", _severity, _settings);
}

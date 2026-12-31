using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Etl.Evaluations.ComponentIo;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of EvaluationTypesOfARun.feature (FDW-9496): the ComponentIo and PipelineRun options of <see cref="EvaluationTypes"/> as a host reads them, and the ComponentIo
/// evaluator measuring a component's run. They replace the xUnit cases of the 1.8.0 types of the same names.
/// </summary>
[Binding]
internal sealed class EvaluationTypesOfARunSteps
{
    private IEvaluationType? _type;
    private ComponentRun? _run;
    private Result<Measurement>? _measured;

    private IEvaluationType Type() => Assert.IsAssignableFrom<IEvaluationType>(_type);

    [When("the evaluation type {string} is read")]
    public void TheTypeIsRead(string name) => _type = EvaluationTypes.ByName(name);

    [Then("it judges {string}")]
    public void ItJudges(string subject) => Assert.Equal([subject], Type().Judges.Select(judged => judged.Name));

    [Then("it measures these fields, each of its kind:")]
    public void ItMeasures(DataTable fields) =>
        Assert.Equal(fields.Rows.Select(row => (row["field"], row["kind"])), Type().Fields.Select(field => (field.Name, field.Kind.Name)));

    [Then("it states no configuration field of its own")]
    public void ItStatesNoConfigurationField() => Assert.Empty(Type().ConfigurationFields);

    [Then("it states the required configuration field {string}, with the choices {string}")]
    public void ItStatesTheConfigurationField(string name, string choices)
    {
        var field = Assert.Single(Type().ConfigurationFields);
        Assert.Equal(name, field.Name);
        Assert.True(field.IsRequired);
        Assert.Equal(choices.Split(", "), field.Choices);
    }

    [Then("of the kinds of subject it attaches only at {string}")]
    public void ItAttachesOnlyAt(string kind) => Assert.Equal([kind], EvaluationSubjectKinds.All().Where(Type().CanAttachAt).Select(attached => attached.Name));

    [Given("a component's run that took in {int} rows, passed {int} on and rejected {int}, with no run time and no result code")]
    public void AComponentsRun(int rowsIn, int rowsOut, int rejected) =>
        _run = new ComponentRun(Guid.NewGuid(), "load/check", Guid.NewGuid(), null, DateTimeOffset.UnixEpoch, rowsIn, rowsOut, rejected, null, null);

    [When("the ComponentIo evaluator measures it")]
    public async Task TheEvaluatorMeasures() =>
        _measured = await new ComponentIoEvaluator(new ComponentIoEvaluationConfiguration { Name = "rows", Implementation = "ComponentIo" }, NullLogger<ComponentIoEvaluator>.Instance)
            .Measure(Assert.IsType<ComponentRun>(_run), TestContext.Current.CancellationToken);

    [Then("it measured these values and no other:")]
    public void ItMeasuredTheseValues(DataTable values)
    {
        var measured = Assert.IsAssignableFrom<Result<Measurement>>(_measured);
        Assert.True(measured.IsSuccess, measured.CurrentMessage);
        Assert.Equal(
            values.Rows.Select(row => (row["field"], (object?)long.Parse(row["value"], CultureInfo.InvariantCulture))).OrderBy(pair => pair.Item1, StringComparer.Ordinal),
            Assert.IsType<Measurement>(measured.ShouldHaveSucceeded()).Values.Select(pair => (pair.Key, pair.Value)).OrderBy(pair => pair.Key, StringComparer.Ordinal));
    }
}

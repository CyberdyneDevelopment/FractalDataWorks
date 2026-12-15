using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Quality.Evaluations.QualityInReferenceSet;
using Reqnroll;
using Xunit;

namespace Fdw.Web.Api.Tests.Endpoints.Quality;

/// <summary>The steps of the described allowed values of an InReferenceSet evaluation (FDW-9497).</summary>
[Binding]
internal sealed class QualityValueDescriptionSteps
{
    private readonly QualityEvaluationWorld _world;
    private readonly QualityValueDescriptionStore _store;
    private readonly Dictionary<string, Guid> _valueIds = new(StringComparer.Ordinal);
    private IReadOnlyList<string> _found = [];
    private IGenericResult? _read;

    public QualityValueDescriptionSteps(QualityEvaluationWorld world, QualityValueDescriptionStore store)
    {
        _world = world;
        _store = store;
    }

    [Given("the evaluation {string} is saved with the value {string} described as {string}")]
    [When("the evaluation {string} is saved with the value {string} described as {string}")]
    public async Task TheRuleIsSavedWithADescribedValue(string rule, string value, string description)
    {
        var held = Value(rule, value);
        held.Description = description;
        _valueIds[value] = held.Id;
        await _store.Save(_world.Evaluation(rule));
    }

    [Given("the evaluation {string} is saved")]
    public Task TheRuleIsSaved(string rule) => _store.Save(_world.Evaluation(rule));

    [Given("the store refuses every read of descriptions")]
    public void TheStoreRefusesEveryRead() => _store.ReadsRefused = true;

    [When("the evaluation {string} is read again from the store")]
    public async Task TheRuleIsReadAgain(string rule)
    {
        foreach (var value in InReferenceSet(rule).Values)
        {
            value.Description = null;
        }

        await TheRuleIsRead(rule);
        Assert.True(_read?.IsSuccess, _read?.CurrentMessage);
    }

    [When("the evaluation {string} is read from the store")]
    public async Task TheRuleIsRead(string rule) => _read = await _store.Read(_world.Evaluation(rule));

    [When("the evaluations are searched for {string}")]
    public async Task TheEvaluationsAreSearched(string text) => _found = await _store.Search(text);

    [When("the allowed values of {string} are changed to {string} and the evaluation is saved")]
    public async Task TheAllowedValuesAreChanged(string rule, string values)
    {
        var held = InReferenceSet(rule);
        var built = QualityEvaluationWorld.Build("QualityInReferenceSet", held.Id, held.Name, held.Severity, $"FieldName={held.FieldName}; Values={values}");
        Assert.True(built.IsSuccess, built.CurrentMessage);
        var changed = Assert.IsAssignableFrom<IEvaluationImplementationConfiguration>(built.Value);

        // As the replace route does: a value the change keeps keeps its Id, and so its description.
        Assert.IsAssignableFrom<IDescribesItsChildren>(QualityEvaluationWorld.Type("QualityInReferenceSet")).KeepChildren(changed, held);
        _world.Replace(changed);
        await _store.Save(changed);
    }

    [When("the references of {string} are removed")]
    public Task TheReferencesAreRemoved(string rule) => _store.Remove(_world.Evaluation(rule).Id);

    [Then("the store holds these value descriptions owned by {string}:")]
    public void TheStoreHoldsTheseValueDescriptions(string rule, DataTable expected) =>
        Assert.Equal(
            expected.Rows.Select(row => (row["value"], row["description"])).ToList(),
            _store.OwnedBy(_world.Evaluation(rule).Id, QualityInReferenceSetValueDescriptionType.OptionName));

    [Then("the value {string} of {string} reads {string}")]
    public void TheValueReads(string value, string rule, string description) => Assert.Equal(description, Value(rule, value).Description);

    [Then("the value {string} of {string} reads no description")]
    public void TheValueReadsNoDescription(string value, string rule) => Assert.Null(Value(rule, value).Description);

    [Then("the value {string} of {string} kept its Id and reads {string}")]
    public void TheValueKeptItsId(string value, string rule, string description)
    {
        var held = Value(rule, value);
        Assert.Equal((_valueIds[value], description), (held.Id, held.Description));
    }

    [Then("no description owned by an evaluation was read")]
    public void NoOwnedDescriptionWasRead() => Assert.Equal(0, _store.OwnedReads);

    [Then("the read fails with the store's refusal")]
    public void TheReadFails()
    {
        var read = Assert.IsAssignableFrom<IGenericResult>(_read);
        Assert.Equal((true, _store.ReadRefusal.Message), (read.IsFailure, read.CurrentMessage));
    }

    [Then("no column of the allowed values' table holds a description")]
    public void NoColumnHoldsADescription()
    {
        var mapper = PocoMapperCollection.ByName(nameof(QualityInReferenceSetEvaluationValueConfiguration));
        Assert.NotSame(PocoMapperCollection.NotFound, mapper);
        Assert.DoesNotContain(nameof(QualityInReferenceSetEvaluationValueConfiguration.Description), mapper.GetPropertyNames());
    }

    [Then("the search finds only {string}")]
    public void TheSearchFindsOnly(string rule) => Assert.Equal(rule, Assert.Single(_found));

    [Then("the store holds no description of {string} or of its values")]
    public void TheStoreHoldsNoDescription(string rule) => Assert.Equal(0, _store.Of(_world.Evaluation(rule).Id));

    private QualityInReferenceSetEvaluationConfiguration InReferenceSet(string rule) =>
        Assert.IsType<QualityInReferenceSetEvaluationConfiguration>(_world.Evaluation(rule));

    private QualityInReferenceSetEvaluationValueConfiguration Value(string rule, string value) =>
        Assert.Single(InReferenceSet(rule).Values, held => string.Equals(held.Value, value, StringComparison.Ordinal));
}

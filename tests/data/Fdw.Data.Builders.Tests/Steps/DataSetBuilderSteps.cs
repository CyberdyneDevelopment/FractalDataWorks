using System;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.ServiceTypes;
using Reqnroll;

namespace Fdw.Data.Builders.Tests.Steps;

/// <summary>The steps of DataSetBuilder.feature: a data set builder is set up, built, and the data set or the refusal is read.</summary>
[Binding]
internal sealed class DataSetBuilderSteps
{
    private readonly BuilderScenario _scenario;

    public DataSetBuilderSteps(BuilderScenario scenario) => _scenario = scenario;

    private SimpleDataSetConfiguration Built => _scenario.DataSetResult.ShouldNotBeNull().ShouldHaveSucceeded()!;

    [Given("a data set builder with the name {string}, a record type, the key field {string} and the field {string}")]
    public void AValidDataSetBuilder(string name, string keyField, string field) =>
        _scenario.DataSet = new DataSetConfigurationBuilder()
            .WithName(name)
            .WithRecordType<TestRecord>()
            .AddField(keyField, "Int32", isKey: true, isRequired: false)
            .AddKeyField(keyField, "Surrogate")
            .AddField(field, "String", isKey: false, isRequired: false);

    [Given("a data set builder with the name {string} and a record type")]
    public void ADataSetBuilderWithANameAndARecordType(string name) =>
        _scenario.DataSet = new DataSetConfigurationBuilder()
            .WithName(name)
            .WithRecordType<TestRecord>();

    [Given("a data set builder with the name {string}, a record type given as a type value and the key field {string}")]
    public void ADataSetBuilderWithARecordTypeGivenAsATypeValue(string name, string keyField) =>
        _scenario.DataSet = new DataSetConfigurationBuilder()
            .WithName(name)
            .WithRecordType(typeof(TestRecord))
            .AddField(keyField, "Int32", isKey: true, isRequired: false)
            .AddKeyField(keyField, "Surrogate");

    [Given("a data set builder with {string}")]
    public void ADataSetBuilderWith(string situation) => _scenario.DataSet = BuilderFor(situation);

    [Given("the field {string} of type {string} is added, marked as key")]
    public void AFieldIsAddedThatIsKey(string name, string typeName) => _scenario.DataSet.AddField(name, typeName, isKey: true, isRequired: false);

    [Given("the field {string} of type {string} is added, not marked as key and not required")]
    [When("the field {string} of type {string} is added, not marked as key and not required")]
    public void AFieldIsAddedThatIsNotKeyAndNotRequired(string name, string typeName) =>
        _scenario.DataSet.AddField(name, typeName, isKey: false, isRequired: false);

    [Given("the data set's description is set to {string}")]
    [When("the data set's description is set to {string}")]
    public void TheDescriptionIsSet(string description) => _scenario.DataSet.WithDescription(description);

    [Given("the source {string} for the connection type {string} with the priority {int} and filter pushdown is added")]
    [When("the source {string} for the connection type {string} with the priority {int} and filter pushdown is added")]
    public void ASourceIsAdded(string sourceName, string connectionType, int priority) =>
        _scenario.DataSet.AddSource(sourceName, connectionType, priority: priority, supportsPredicatePushdown: true);

    [When("a source with an empty source name for the connection type {string} with the priority {int} and filter pushdown is added")]
    public void ASourceWithAnEmptyNameIsAdded(string connectionType, int priority) =>
        _scenario.DataSet.AddSource(string.Empty, connectionType, priority: priority, supportsPredicatePushdown: true);

    [When("no field is added")]
    public void NoFieldIsAdded() => _scenario.DataSet.AddField((DataSetFieldConfiguration)null!);

    [When("no field-building function is added")]
    public void NoFieldBuildingFunctionIsAdded() =>
        _scenario.DataSet.AddField((Func<DataSetFieldConfigurationBuilder, Result<DataSetFieldConfiguration>>)null!);

    [When("no list of fields is added")]
    public void NoListOfFieldsIsAdded() => _scenario.DataSet.AddFields(null!);

    [When("a ready-made field {string} of type {string} marked as key is added")]
    public void AReadyMadeKeyFieldIsAdded(string name, string typeName) =>
        _scenario.DataSet.AddField(new DataSetFieldConfiguration { Name = name, TypeName = typeName, IsKey = true });

    [When("a calculated field {string} of the text type given as a type value, that may hold no value, is added")]
    public void ACalculatedFieldIsAddedWithATypeValue(string name) =>
        _scenario.DataSet.WithCalculatedField(name, typeof(string), row => "test", isNullable: true);

    [When("a calculated field {string} of the text type given as a type argument, that may hold no value and has the description {string}, is added")]
    public void ACalculatedFieldIsAddedWithATypeArgument(string name, string description) =>
        _scenario.DataSet.WithCalculatedField<string>(name, row => "test", isNullable: true, description: description);

    [Given("the key field {string} is added to the key fields")]
    [When("the key field {string} is added to the key fields")]
    public void AKeyFieldIsAdded(string fieldName) => _scenario.DataSet.AddKeyField(fieldName, "Surrogate");

    [When("the key field {string} is given the key type {string}")]
    public void AKeyFieldIsGivenAKeyType(string fieldName, string keyType) => _scenario.DataSet.AddKeyField(fieldName, keyType);

    [When("an empty key field is added to the key fields")]
    public void AnEmptyKeyFieldIsAdded() => _scenario.DataSet.AddKeyField(string.Empty, "Surrogate");

    [When("the key fields {string} are added together")]
    public void KeyFieldsAreAddedTogether(string fieldNames) =>
        _scenario.DataSet.AddKeyFields(fieldNames.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), "Natural");

    [When("no list of key fields is added")]
    public void NoListOfKeyFieldsIsAdded() => _scenario.DataSet.AddKeyFields(null!, "Natural");

    [When("no list of sources is added")]
    public void NoListOfSourcesIsAdded() => _scenario.DataSet.AddSources(null!);

    [When("a list of fields holding one field that is not there is added")]
    public void AListOfFieldsHoldingNoFieldIsAdded() => _scenario.DataSet.AddFields(new DataSetFieldConfiguration[] { null! });

    [When("a list of key fields holding a blank name is added")]
    public void AListOfKeyFieldsHoldingABlankNameIsAdded() => _scenario.DataSet.AddKeyFields(new[] { " " }, "Natural");

    [When("a list of sources holding one source that is not there is added")]
    public void AListOfSourcesHoldingNoSourceIsAdded() => _scenario.DataSet.AddSources(new DataSetSourceConfiguration[] { null! });

    [When("a field-building function whose field has no name is added")]
    public void AFieldBuildingFunctionWhoseFieldHasNoNameIsAdded() =>
        _scenario.DataSet.AddField(builder => builder.WithTypeName("Int32").AsOptional().Build());

    [When("a field-building function that answers a cancel is added")]
    public void AFieldBuildingFunctionThatAnswersACancelIsAdded() =>
        _scenario.DataSet.AddField(_ => Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<DataSetFieldConfiguration>());

    [Then("the build ends cancelled and is not a failure")]
    public void TheBuildEndsCancelled()
    {
        // A cancel is not a failure (FDW-6067): the builder passes the field's cancel up whole, and never refuses it as an absent field.
        var result = _scenario.Last.ShouldNotBeNull();
        result.IsCancelled.ShouldBeTrue();
        result.IsFailure.ShouldBeFalse();
    }

    [When("the data set builder is reset")]
    public void TheDataSetBuilderIsReset() => _scenario.DataSet.Reset();

    [When("the data set is built")]
    public void TheDataSetIsBuilt() => _scenario.Record(_scenario.DataSet.Build());

    [Then("the data set's name is {string}")]
    public void TheNameIs(string name) => Built.Name.ShouldBe(name);

    [Then("the number of fields is {int}")]
    public void TheNumberOfFieldsIs(int count) => Built.Fields.Count.ShouldBe(count);

    [Then("the number of key fields is {int}")]
    public void TheNumberOfKeyFieldsIs(int count) => Built.KeyFields.Count.ShouldBe(count);

    [Then("the number of source ids is {int}")]
    public void TheNumberOfSourceIdsIs(int count) => Built.SourceIds.Count.ShouldBe(count);

    [Then("the key fields include {string}")]
    public void TheKeyFieldsInclude(string fieldName) => Built.KeyFields.ShouldContain(keyField => keyField.KeyName == fieldName);

    [Then("the key field {string} has the key type {string}")]
    public void TheKeyFieldHasTheKeyType(string fieldName, string keyType) =>
        Built.KeyFields.ShouldContain(keyField => keyField.KeyName == fieldName && keyField.KeyType == keyType);

    [Then("the data set has no category")]
    public void TheDataSetHasNoCategory() => Built.CategoryId.ShouldBeNull();

    [Then("the data set's version is {string}")]
    public void TheVersionIs(string version) => Built.Version.ShouldBe(version);

    [Then("the data set's version is the one the data set kind declares")]
    public void TheVersionIsTheOneTheKindDeclares()
    {
        ServiceTypeDefaults.TryResolve(DataSetTypes.ByName(SimpleDataSetConfiguration.ImplementationName), DataSetDeclaredDefaults.Version, out var declared)
            .ShouldBeTrue();
        Built.Version.ShouldBe(declared);
    }

    [Then("the data set's id is not empty")]
    public void TheIdIsNotEmpty() => Built.Id.ShouldNotBe(Guid.Empty);

    [Then("the data set's record type name is not blank")]
    public void TheRecordTypeNameIsNotBlank() => Built.RecordTypeName.ShouldNotBeNullOrWhiteSpace();

    private static DataSetConfigurationBuilder BuilderFor(string situation) => situation switch
    {
        "no name" => new DataSetConfigurationBuilder()
            .WithRecordType<TestRecord>()
            .AddField("Id", "Int32", isKey: true, isRequired: false),
        "a blank name" => new DataSetConfigurationBuilder()
            .WithName("  ")
            .WithRecordType<TestRecord>()
            .AddField("Id", "Int32", isKey: true, isRequired: false),
        "no record type" => new DataSetConfigurationBuilder()
            .WithName("Customers")
            .AddField("Id", "Int32", isKey: true, isRequired: false),
        "no fields" => new DataSetConfigurationBuilder()
            .WithName("Customers")
            .WithRecordType<TestRecord>()
            .AddKeyField("Id", "Surrogate"),
        "no key fields" => new DataSetConfigurationBuilder()
            .WithName("Customers")
            .WithRecordType<TestRecord>()
            .AddField("Name", "String", isKey: false, isRequired: false),
        "two fields of the same name" => new DataSetConfigurationBuilder()
            .WithName("Customers")
            .WithRecordType<TestRecord>()
            .AddField("Id", "Int32", isKey: true, isRequired: false)
            .AddField("Id", "String", isKey: false, isRequired: false),
        "a key field that is not one of its fields" => new DataSetConfigurationBuilder()
            .WithName("Customers")
            .WithRecordType<TestRecord>()
            .AddField("Id", "Int32", isKey: false, isRequired: false)
            .AddKeyField("NonExistent", "Surrogate"),
        _ => throw new ArgumentOutOfRangeException(nameof(situation), situation, "No data set builder is set up for this situation."),
    };

    private sealed class TestRecord
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;
    }
}

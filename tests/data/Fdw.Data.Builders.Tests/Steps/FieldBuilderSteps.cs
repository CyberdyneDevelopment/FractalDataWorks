using System;
using Fdw.Data.DataSets.Abstractions;
using Reqnroll;

namespace Fdw.Data.Builders.Tests.Steps;

/// <summary>The steps of FieldBuilder.feature: a field builder is set up, built, and the field or the refusal is read.</summary>
[Binding]
internal sealed class FieldBuilderSteps
{
    private readonly BuilderScenario _scenario;

    public FieldBuilderSteps(BuilderScenario scenario) => _scenario = scenario;

    private DataSetFieldConfiguration Built => _scenario.FieldResult.ShouldNotBeNull().ShouldHaveSucceeded()!;

    [Given("a field builder with the name {string}, the .NET type int and marked as optional")]
    public void AValidFieldBuilder(string name) =>
        _scenario.Field = new DataSetFieldConfigurationBuilder()
            .WithName(name)
            .WithType<int>()
            .AsOptional();

    [Given("a field builder with the name {string}")]
    public void AFieldBuilderWithAName(string name) =>
        _scenario.Field = new DataSetFieldConfigurationBuilder().WithName(name);

    [Given("a field builder with {string}")]
    public void AFieldBuilderWith(string situation) => _scenario.Field = BuilderFor(situation);

    [Given("the field's type is stated by the .NET type {word} as a type argument")]
    [When("the field's type is stated by the .NET type {word} as a type argument")]
    public void TheTypeIsStatedAsATypeArgument(string typeWord) =>
        _scenario.Field = typeWord switch
        {
            "int" => _scenario.Field.WithType<int>(),
            "string" => _scenario.Field.WithType<string>(),
            "decimal" => _scenario.Field.WithType<decimal>(),
            _ => throw new ArgumentOutOfRangeException(nameof(typeWord), typeWord, "No type argument is set up for this type."),
        };

    [Given("the field's type is stated by the .NET type {word} as a type value")]
    [When("the field's type is stated by the .NET type {word} as a type value")]
    public void TheTypeIsStatedAsATypeValue(string typeWord) =>
        _scenario.Field = _scenario.Field.WithType(typeWord switch
        {
            "decimal" => typeof(decimal),
            _ => throw new ArgumentOutOfRangeException(nameof(typeWord), typeWord, "No type value is set up for this type."),
        });

    [Given("the field's type name is stated as {string}")]
    [When("the field's type name is stated as {string}")]
    public void TheTypeNameIsStated(string typeName) => _scenario.Field.WithTypeName(typeName);

    [Given("the field is marked as key")]
    [When("the field is marked as key")]
    public void TheFieldIsMarkedAsKey() => _scenario.Field.AsKey();

    [Given("the field is marked as required")]
    [When("the field is marked as required")]
    public void TheFieldIsMarkedAsRequired() => _scenario.Field.AsRequired();

    [Given("the field is marked as optional")]
    [When("the field is marked as optional")]
    public void TheFieldIsMarkedAsOptional() => _scenario.Field.AsOptional();

    [Given("the field is marked as indexed")]
    [When("the field is marked as indexed")]
    public void TheFieldIsMarkedAsIndexed() => _scenario.Field.AsIndexed();

    [Given("the field's description is set to {string}")]
    [When("the field's description is set to {string}")]
    public void TheDescriptionIsSet(string description) => _scenario.Field.WithDescription(description);

    [Given("the field's maximum length is set to {int}")]
    [When("the field's maximum length is set to {int}")]
    public void TheMaximumLengthIsSet(int maxLength) => _scenario.Field.WithMaxLength(maxLength);

    [Given("the field's default value is set to the text {string}")]
    [When("the field's default value is set to the text {string}")]
    public void TheDefaultValueIsSetToText(string defaultValue) => _scenario.Field.WithDefaultValue(defaultValue);

    [When("the field's default value is set to the number {int} given as an object")]
    public void TheDefaultValueIsSetToAnObject(int defaultValue) => _scenario.Field.WithDefaultValue((object)defaultValue);

    [When("the field builder is reset")]
    public void TheFieldBuilderIsReset() => _scenario.Field.Reset();

    [When("the field is built")]
    public void TheFieldIsBuilt() => _scenario.Record(_scenario.Field.Build());

    [When("fields are built from a name, the type int and these statements:")]
    public void FieldsAreBuiltFromStatements(Table table)
    {
        foreach (var row in table.Rows)
        {
            var builder = new DataSetFieldConfigurationBuilder().WithName(row["field"]).WithType<int>();
            foreach (var statement in row["statements"].Split(" and then ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                Apply(builder, statement);
            }

            _scenario.BuiltFields[row["field"]] = builder.Build();
        }
    }

    [When("the field's type is stated from the date and time type through a type argument")]
    public void TheTypeIsStatedFromTheDateAndTimeType() => _scenario.Field.WithType<DateTime>();

    [When("the field's type is stated from the web address type through a type value")]
    public void TheTypeIsStatedFromTheWebAddressType() => _scenario.Field.WithType(typeof(Uri));

    [Then("the field's name is {string}")]
    public void TheNameIs(string name) => Built.Name.ShouldBe(name);

    [Then("the field's type name is {string}")]
    public void TheTypeNameIs(string typeName) => Built.TypeName.ShouldBe(typeName);

    [Then("the field's description is {string}")]
    public void TheDescriptionIs(string description) => Built.Description.ShouldBe(description);

    [Then("the field is a key field")]
    public void TheFieldIsAKeyField() => Built.IsKey.ShouldBeTrue();

    [Then("the field is required")]
    public void TheFieldIsRequired() => Built.IsRequired.ShouldBeTrue();

    [Then("the field is not required")]
    public void TheFieldIsNotRequired() => Built.IsRequired.ShouldBeFalse();

    [Then("the field is indexed")]
    public void TheFieldIsIndexed() => Built.IsIndexed.ShouldBeTrue();

    [Then("the field's maximum length is {int}")]
    public void TheMaximumLengthIs(int maxLength) => Built.MaxLength.ShouldBe(maxLength);

    [Then("the field's default value is {string}")]
    public void TheDefaultValueIs(string defaultValue) => Built.DefaultValue.ShouldBe(defaultValue);

    [Then("whether each field may hold no value is:")]
    public void WhetherEachFieldMayHoldNoValue(Table table)
    {
        foreach (var row in table.Rows)
        {
            _scenario.BuiltFields[row["field"]].ShouldHaveSucceeded()!.IsNullable.ShouldBe(string.Equals(row["may hold no value"], "yes", StringComparison.Ordinal));
        }
    }

    private static void Apply(DataSetFieldConfigurationBuilder builder, string statement)
    {
        switch (statement)
        {
            case "required":
                builder.AsRequired();
                break;
            case "key":
                builder.AsKey();
                break;
            case "optional":
                builder.AsOptional();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(statement), statement, "No statement is set up for this word.");
        }
    }

    private static DataSetFieldConfigurationBuilder BuilderFor(string situation) => situation switch
    {
        "no name" => new DataSetFieldConfigurationBuilder().WithType<int>(),
        "a blank name" => new DataSetFieldConfigurationBuilder().WithName("  ").WithType<int>(),
        "no type" => new DataSetFieldConfigurationBuilder().WithName("CustomerId"),
        _ => throw new ArgumentOutOfRangeException(nameof(situation), situation, "No field builder is set up for this situation."),
    };
}

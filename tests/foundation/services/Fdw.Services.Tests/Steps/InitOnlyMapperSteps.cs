using System;
using System.Collections.Generic;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Results;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.Tests.Steps;

/// <summary>The steps of the mapper's answers for an init-only property (FDW-8590): InitOnlyAtStart.feature.</summary>
[Binding]
internal sealed class InitOnlyMapperSteps
{
    private readonly InitOnlyDomainRecord _row = new();
    private readonly List<IGenericResult> _answers = [];
    private IReadOnlyList<string>? _names;

    [When("the mapper of a type with an init-only property is asked to set that property")]
    public void SetTheInitOnlyProperty() => _answers.Add(Mapper().SetValue(_row, nameof(InitOnlyDomainRecord.Label), "set"));

    [When("the mapper of a type with an init-only property is asked to set a property with a setter and a column it does not map")]
    public void SetASettableAndAnUnmappedColumn()
    {
        _answers.Add(Mapper().SetValue(_row, nameof(InitOnlyDomainRecord.Name), "set"));
        _answers.Add(Mapper().SetValue(_row, "NotAColumnOfTheType", "set"));
    }

    [When("the mapper of a type with an init-only property is asked which properties it cannot set")]
    public void AskTheInitOnlyNames() => _names = Mapper().InitOnlyPropertyNames;

    [Then("the answer is a failure with the code {string}")]
    public void TheAnswerIsAFailure(string code)
    {
        var answer = _answers.ShouldHaveSingleItem();
        answer.IsFailure.ShouldBeTrue();
        answer.Messages[^1].Code.ShouldBe(code);
    }

    [Then("the property is not set")]
    public void ThePropertyIsNotSet() => _row.Label.ShouldBeEmpty();

    [Then("both answers are success")]
    public void BothAnswersAreSuccess()
    {
        _answers.Count.ShouldBe(2);
        _answers.ShouldAllBe(answer => answer.IsSuccess);
    }

    [Then("the property with a setter is set")]
    public void ThePropertyWithASetterIsSet() => _row.Name.ShouldBe("set");

    [Then("it states {string}")]
    public void ItStates(string name) => _names.ShouldNotBeNull().ShouldContain(name);

    private static IPocoMapper Mapper()
    {
        var mapper = PocoMapperCollection.ByName(nameof(InitOnlyDomainRecord));
        mapper.ShouldNotBe(PocoMapperCollection.NotFound, "The generator makes a mapper of the type; a missing one means it did not run.");
        return mapper;
    }
}

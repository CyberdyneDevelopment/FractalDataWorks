using System.Collections.Generic;
using System.Text.Json;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Query;

/// <summary>
/// FDW-8148: a domain query route that declares its records' own description may be filtered on it. The translator turns a condition on it into a condition on the
/// own description, which the domain provider answers over the description table; a sort on it, and a filter on any other filled field, stay refused.
/// </summary>
[Trait("Category", "Api")]
public sealed class QueryDescriptionFilterTests
{
    private static readonly QueryableField Name = new("name", "Name", typeof(string));
    private static readonly QueryableField Description = QueryableField.Description<DescribedThing>("description", nameof(DescribedThing.Description), thing => thing.Description);
    private static readonly QueryableField Notes = QueryableField.Filled<DescribedThing>("notes", nameof(DescribedThing.Description), typeof(string), thing => thing.Description);

    [Fact]
    [Trait("Priority", "P0")]
    public void ADescriptionIsAFilledFieldThatCanBeFilteredByContainsStartsWithOrEqual()
    {
        Description.IsFilled.ShouldBeTrue();
        Description.IsDescription.ShouldBeTrue();
        Description.IsFilterable.ShouldBeTrue();
        Description.FilterOperators.ShouldBe(new[] { "Contains", "StartsWith", "Equal" });
        Notes.IsDescription.ShouldBeFalse();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Contains")]
    [InlineData("StartsWith")]
    [InlineData("Equal")]
    public void AConditionOnTheDescriptionBecomesAConditionOnTheOwnDescription(string match)
    {
        var domain = Translator().ToDomainQuery(new ResourceQueryRequest { Filter = Leaf("DESCRIPTION", match, "\"ledger\"") }, 25);

        domain.HasSucceeded(out var domainValue).ShouldBeTrue(domain.CurrentMessage);
        var described = domainValue!.Filter!.Root.ShouldBeOfType<OwnDescriptionFilter>();
        described.Search.Text.ShouldBe("ledger");
        described.Search.Match.Name.ShouldBe(match);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AConditionOnTheDescriptionKeepsItsPlaceInAGroup()
    {
        var domain = Translator().ToDomainQuery(new ResourceQueryRequest
        {
            Filter = new QueryFilterNode { Logic = "Or", Nodes = [Leaf("name", "Equal", "\"alpha\""), Leaf("description", "Contains", "\"ledger\"")] },
        }, 25);

        domain.HasSucceeded(out var domainValue).ShouldBeTrue(domain.CurrentMessage);
        var group = domainValue!.Filter!.Root.ShouldBeOfType<FilterGroup>();
        group.Operator.ShouldBe(LogicalOperator.Or);
        group.Nodes[0].ShouldBeOfType<FilterCondition>().PropertyName.ShouldBe("Name");
        group.Nodes[1].ShouldBeOfType<OwnDescriptionFilter>().Search.Text.ShouldBe("ledger");
    }

    [Theory]
    [Trait("Priority", "P1")]
    [InlineData("42")]
    [InlineData("\"\"")]
    [InlineData("null")]
    public void AConditionOnTheDescriptionThatComparesNoTextIsRefused(string value)
    {
        var refusals = new Refusals();

        var domain = Translator(refusals).ToDomainQuery(new ResourceQueryRequest { Filter = Leaf("description", "Contains", value) }, 25);

        domain.IsFailure.ShouldBeTrue();
        refusals.Reasons.ShouldHaveSingleItem().ShouldContain("description");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AFilterOnTheDescriptionPassesTheFilledFieldCheckAndASortOnItDoesNot()
    {
        var filtered = new QueryRequest { Filter = Leaf("description", "Contains", "\"ledger\"") };
        var sorted = new QueryRequest { Sort = [new QuerySort { Field = "description", Direction = "Ascending" }] };

        QueryableFieldDeclarations.Refuse("things", filtered, [Name, Description], NullLogger<QueryDescriptionFilterTests>.Instance).IsSuccess.ShouldBeTrue();
        var refused = QueryableFieldDeclarations.Refuse("things", sorted, [Name, Description], NullLogger<QueryDescriptionFilterTests>.Instance);
        refused.IsFailure.ShouldBeTrue();
        refused.Messages[^1].Code.ShouldBe("RESTENDPOINTS-20003");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AFilterOnAFilledFieldThatIsNotTheDescriptionIsStillRefused()
    {
        var request = new QueryRequest { Filter = Leaf("notes", "Contains", "\"ledger\"") };

        var refused = QueryableFieldDeclarations.Refuse("things", request, [Name, Description, Notes], NullLogger<QueryDescriptionFilterTests>.Instance);

        refused.IsFailure.ShouldBeTrue();
        refused.Messages[^1].Code.ShouldBe("RESTENDPOINTS-20002");
    }

    private static QueryTranslator Translator(Refusals? refusals = null)
        => QueryTranslator.Create([Name, Description], "things", refusals ?? new Refusals()).ShouldHaveSucceeded()!;

    private static QueryFilterNode Leaf(string field, string op, string valueJson)
    {
        using var document = JsonDocument.Parse(valueJson);
        return new QueryFilterNode { Field = field, Operator = op, Value = document.RootElement.Clone() };
    }

    private sealed class Refusals : IQueryRefusals
    {
        public List<string> Reasons { get; } = [];

        public Result<T> Invalid<T>(string reason)
        {
            Reasons.Add(reason);
            return Failure.From(new GenericMessage(reason));
        }

        public Result<T> Invalid<T>(string reason, Result cause)
        {
            Reasons.Add(reason);
            return cause.Caused(new GenericMessage(reason)).PassUp<T>();
        }
    }
}

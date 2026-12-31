using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of RuleCriteria.feature (FDW-3936, FDW-9493): the stored rows of a rule, chosen by a scenario from the shapes below, read by
/// <see cref="EvaluationCriteriaReader"/>.
/// </summary>
[Binding]
internal sealed class RuleCriteriaSteps
{
    private readonly CapturingLogger _logger = new();
    private EvaluationRuleConfiguration? _rule;
    private Result<IFilterNode>? _read;

    private static EvaluationFilterConditionConfiguration Condition(string field, string op, string? value, string dataType, int ordinal = 1) =>
        new() { Id = Guid.NewGuid(), Ordinal = ordinal, FieldName = field, Operator = op, Value = value, DataType = dataType };

    private static EvaluationFilterConditionConfiguration X() => Condition("x", "Equal", "1", "Int64");

    private static EvaluationFilterGroupConfiguration Group(string op, Guid? parent, int ordinal, params EvaluationFilterConditionConfiguration[] conditions) =>
        new() { Id = Guid.NewGuid(), ParentGroupId = parent, Operator = op, Ordinal = ordinal, Conditions = [.. conditions] };

    private static EvaluationRuleConfiguration Rule(params EvaluationFilterGroupConfiguration[] groups) =>
        new() { Id = Guid.NewGuid(), Ordinal = 2, PolicyId = Guid.NewGuid(), FilterGroups = [.. groups] };

    private static EvaluationRuleConfiguration Nested()
    {
        var root = Group("Any", null, 1, Condition("consecutiveFailures", "GreaterThanOrEqual", "3", "Int64"));
        var inner = Group("All", root.Id, 1, Condition("rejected", "GreaterThan", "10", "Int64"), Condition("runTime", "GreaterThan", "00:05:00", "TimeSpan", 2));
        return Rule(root, inner);
    }

    // Two groups below the root, each hanging from the other.
    private static EvaluationRuleConfiguration CycleBelowTheRoot()
    {
        var root = Group("All", null, 1, X());
        var a = Group("All", root.Id, 1, X());
        var b = Group("All", a.Id, 1, X());
        a.ParentGroupId = b.Id;
        return Rule(root, a, b);
    }

    // The same two groups, numbered after the root and hanging from a group that is not the root.
    private static EvaluationRuleConfiguration CycleBesideTheRoot()
    {
        var root = Group("All", null, 1, X());
        var a = Group("All", Guid.NewGuid(), 2, X());
        var b = Group("All", a.Id, 3, X());
        a.ParentGroupId = b.Id;
        return Rule(root, a, b);
    }

    // The shapes a scenario chooses from, by the words it uses.
    private static readonly Dictionary<string, Func<EvaluationRuleConfiguration>> Shapes = new(StringComparer.Ordinal)
    {
        ["any of failures at least 3, or all of rejected over 10 and run time over 5 minutes"] = Nested,
        ["all of state is null"] = () => Rule(Group("All", null, 1, Condition("state", "IsNull", null, "String"))),
        ["no group"] = () => Rule(),
        ["two groups that hang from none"] = () => Rule(Group("All", null, 1, X()), Group("All", null, 2, X())),
        ["a group whose operator is Maybe"] = () => Rule(Group("Maybe", null, 1, X())),
        ["a group with no condition"] = () => Rule(Group("All", null, 1)),
        ["a comparison NoSuchOperator"] = () => Rule(Group("All", null, 1, Condition("x", "NoSuchOperator", "1", "Int64"))),
        ["an Int64 value one"] = () => Rule(Group("All", null, 1, Condition("x", "Equal", "one", "Int64"))),
        ["Equal with no value"] = () => Rule(Group("All", null, 1, Condition("x", "Equal", null, "Int64"))),
        ["a Decimal value"] = () => Rule(Group("All", null, 1, Condition("x", "Equal", "1", "Decimal"))),
        ["a comparison In"] = () => Rule(Group("All", null, 1, Condition("x", "In", "1", "Int64"))),
        ["two groups that hang from each other"] = CycleBelowTheRoot,
        ["a group that hangs from a group the rule does not hold"] = () => Rule(Group("All", null, 1, X()), Group("All", Guid.NewGuid(), 2, X())),
        ["two groups that hang from each other beside the root"] = CycleBesideTheRoot,
    };

    private IFilterNode Criteria()
    {
        var read = Assert.IsAssignableFrom<Result<IFilterNode>>(_read);
        Assert.True(read.IsSuccess, read.CurrentMessage);
        return Assert.IsAssignableFrom<IFilterNode>(read.ShouldHaveSucceeded());
    }

    private FilterGroup Root() => Assert.IsType<FilterGroup>(Criteria());

    [Given("the rule's rows are {string}")]
    public void TheRulesRowsAre(string rows) => _rule = Shapes[rows]();

    [When("the criteria are read")]
    public void TheCriteriaAreRead() => _read = EvaluationCriteriaReader.From("FailureRule", Assert.IsType<EvaluationRuleConfiguration>(_rule), _logger);

    [Then("the criteria are an {string} group of {int} node(s)")]
    public void TheCriteriaAreAGroup(string op, int nodes)
    {
        Assert.Equal(op, Root().Operator.Name);
        Assert.Equal(nodes, Root().Nodes.Count);
    }

    [Then("its first node is a condition with the value {int}")]
    public void ItsFirstNodeHasTheValue(int value) => Assert.Equal((long)value, Assert.IsType<FilterCondition>(Root().Nodes[0]).Value);

    [Then("its first node is a condition with no value")]
    public void ItsFirstNodeHasNoValue() => Assert.Null(Assert.IsType<FilterCondition>(Root().Nodes[0]).Value);

    [Then("its second node is an {string} group")]
    public void ItsSecondNodeIsAGroup(string op) => Assert.Equal(op, Assert.IsType<FilterGroup>(Root().Nodes[1]).Operator.Name);

    [Then("{int} failures, {int} rejected and a run time of {int} minutes match")]
    public void TheyMatch(int failures, int rejected, int minutes) => Assert.True(Matches(failures, rejected, minutes));

    [Then("{int} failures, {int} rejected and a run time of {int} minutes do not match")]
    public void TheyDoNotMatch(int failures, int rejected, int minutes) => Assert.False(Matches(failures, rejected, minutes));

    private bool Matches(int failures, int rejected, int minutes) =>
        InMemoryQuery.Matches(
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["consecutiveFailures"] = (long)failures, ["rejected"] = (long)rejected, ["runTime"] = TimeSpan.FromMinutes(minutes) },
            Criteria(),
            NullLogger.Instance).ShouldHaveSucceeded();

    [Then("the criteria are refused")]
    public void TheCriteriaAreRefused() => Assert.True(Assert.IsAssignableFrom<Result<IFilterNode>>(_read).IsFailure);

    [Then("the criteria are refused, saying {string}")]
    public void TheCriteriaAreRefusedSaying(string words)
    {
        TheCriteriaAreRefused();
        Assert.Contains(words, _read?.CurrentMessage ?? string.Empty, StringComparison.Ordinal);
    }

    [Then("the criteria are refused, and the line {string} is the only line written")]
    public void TheCriteriaAreRefusedAndTheLineIsWritten(string code)
    {
        TheCriteriaAreRefused();
        Assert.Equal(OperationsResultCodes.ByName(code).Code, Assert.Single(_logger.Entries).Event.Name);
    }
}

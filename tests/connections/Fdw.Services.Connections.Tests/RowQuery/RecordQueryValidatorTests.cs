using System.Collections.Generic;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections.RowQuery;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Tests.RowQuery;

/// <summary>
/// Unit coverage for <see cref="RecordQueryValidator"/> — the AND-of-equality-or-IN, INNER-join
/// query-shape guard <see cref="RecordQueryEvaluator"/> runs before <see cref="RecordRowMatcher"/>
/// evaluates a command. Anything outside that grammar must fail loud, never silently match/miss rows.
/// </summary>
public sealed class RecordQueryValidatorTests
{
    private sealed class UnrecognisedFilterNode : IFilterNode
    {
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "UnsupportedGrammar")]
    public void ValidateShapeRejectsAnUnrecognisedFilterNodeType()
    {
        var result = RecordQueryValidator.ValidateShape(new UnrecognisedFilterNode(), [], NullLogger<RecordQueryValidatorTests>.Instance);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "UnsupportedGrammar")]
    public void ValidateShapeRejectsAnUnrecognisedFilterNodeTypeNestedInAnAndGroup()
    {
        var group = new FilterGroup
        {
            Operator = LogicalOperator.And,
            Nodes =
            [
                new FilterCondition { PropertyName = "IsCurrent", Operator = new EqualOperator(), Value = true },
                new UnrecognisedFilterNode()
            ]
        };

        var result = RecordQueryValidator.ValidateShape(group, [], NullLogger<RecordQueryValidatorTests>.Instance);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "UnsupportedGrammar")]
    public void ValidateShapeRejectsAGatheredJoinAndARelatedRowsCondition()
    {
        var gathered = new JoinExpression
        {
            TargetContainerName = "Description",
            JoinType = "Inner",
            JoinConditions = [("Id", "ThingId")],
            Gathered = new GatheredRows { Alias = "OwnDescription", OrderField = "Ordinal", TextField = "Text" },
        };
        var related = new RelatedRowsFilter { TargetContainerName = "Description", KeyConditions = [("Id", "ThingId")] };

        RecordQueryValidator.ValidateShape(null, [gathered], NullLogger<RecordQueryValidatorTests>.Instance).IsSuccess.ShouldBeFalse();
        RecordQueryValidator.ValidateShape(related, [], NullLogger<RecordQueryValidatorTests>.Instance).IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    public void ValidateShapeSucceedsForANullFilterAndNoJoins()
    {
        var result = RecordQueryValidator.ValidateShape(null, [], NullLogger<RecordQueryValidatorTests>.Instance);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    public void ValidateShapeSucceedsForASingleEqualityCondition()
    {
        var condition = new FilterCondition { PropertyName = "Name", Operator = new EqualOperator(), Value = "EnvSecrets" };

        var result = RecordQueryValidator.ValidateShape(condition, [], NullLogger<RecordQueryValidatorTests>.Instance);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    public void ValidateShapeSucceedsForASingleInCondition()
    {
        var condition = new FilterCondition { PropertyName = "Id", Operator = new InOperator(), Value = new[] { "a", "b" } };

        var result = RecordQueryValidator.ValidateShape(condition, [], NullLogger<RecordQueryValidatorTests>.Instance);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    public void ValidateShapeSucceedsForAnAndGroupOfEqualityConditions()
    {
        var group = new FilterGroup
        {
            Operator = LogicalOperator.And,
            Nodes =
            [
                new FilterCondition { PropertyName = "IsCurrent", Operator = new EqualOperator(), Value = true },
                new FilterCondition { PropertyName = "IsDeleted", Operator = new EqualOperator(), Value = false }
            ]
        };

        var result = RecordQueryValidator.ValidateShape(group, [], NullLogger<RecordQueryValidatorTests>.Instance);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "OperatorRejection")]
    public void ValidateShapeRejectsANonEqualityOperator()
    {
        var condition = new FilterCondition { PropertyName = "Name", Operator = new NotEqualOperator(), Value = "EnvSecrets" };

        var result = RecordQueryValidator.ValidateShape(condition, [], NullLogger<RecordQueryValidatorTests>.Instance);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "OperatorRejection")]
    public void ValidateShapeRejectsATopLevelOrGroup()
    {
        var group = new FilterGroup
        {
            Operator = LogicalOperator.Or,
            Nodes =
            [
                new FilterCondition { PropertyName = "Name", Operator = new EqualOperator(), Value = "A" },
                new FilterCondition { PropertyName = "Name", Operator = new EqualOperator(), Value = "B" }
            ]
        };

        var result = RecordQueryValidator.ValidateShape(group, [], NullLogger<RecordQueryValidatorTests>.Instance);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "SingleJoin")]
    public void ValidateShapeAcceptsASingleInnerJoinWithOneConditionPair()
    {
        var joins = new List<IJoinExpression>
        {
            new JoinExpression
            {
                TargetContainerName = "SecretManager",
                JoinType = "INNER",
                JoinConditions = [("SecretManagerRowId", "RowId")]
            }
        };

        var result = RecordQueryValidator.ValidateShape(null, joins, NullLogger<RecordQueryValidatorTests>.Instance);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "SingleJoin")]
    public void ValidateShapeAcceptsAJoinThatContinuesFromAnEarlierJoin()
    {
        var joins = new List<IJoinExpression>
        {
            new JoinExpression { TargetContainerName = "SecretManagerConfiguration", JoinType = "INNER", JoinConditions = [("SecretManagerConfigurationRowId", "RowId")] },
            new JoinExpression { SourceContainerName = "SecretManagerConfiguration", TargetContainerName = "SecretManager", JoinType = "INNER", JoinConditions = [("SecretManagerRowId", "RowId")] }
        };

        var result = RecordQueryValidator.ValidateShape(null, joins, NullLogger<RecordQueryValidatorTests>.Instance);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    public void ValidateShapeRejectsAJoinFromAContainerNoEarlierJoinBroughtIn()
    {
        var joins = new List<IJoinExpression>
        {
            new JoinExpression { TargetContainerName = "SecretManagerConfiguration", JoinType = "INNER", JoinConditions = [("SecretManagerConfigurationRowId", "RowId")] },
            new JoinExpression { SourceContainerName = "Other", TargetContainerName = "SecretManager", JoinType = "INNER", JoinConditions = [("SecretManagerRowId", "RowId")] }
        };

        var result = RecordQueryValidator.ValidateShape(null, joins, NullLogger<RecordQueryValidatorTests>.Instance);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "SingleJoin")]
    public void ValidateShapeRejectsALeftJoin()
    {
        var joins = new List<IJoinExpression>
        {
            new JoinExpression { TargetContainerName = "SecretManager", JoinType = "LEFT", JoinConditions = [("SecretManagerRowId", "RowId")] }
        };

        var result = RecordQueryValidator.ValidateShape(null, joins, NullLogger<RecordQueryValidatorTests>.Instance);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "SingleJoin")]
    public void ValidateShapeAcceptsAJoinWithSeveralConditionPairs()
    {
        var joins = new List<IJoinExpression>
        {
            new JoinExpression
            {
                TargetContainerName = "SecretManager",
                JoinType = "INNER",
                JoinConditions = [("SecretManagerRowId", "RowId"), ("TenantRowId", "TenantRowId")]
            }
        };

        var result = RecordQueryValidator.ValidateShape(null, joins, NullLogger<RecordQueryValidatorTests>.Instance);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "DataSets.FDW6809")]
    public void ValidateShapeRejectsAnInnerJoinWithNoCondition()
    {
        var joins = new List<IJoinExpression>
        {
            new JoinExpression { TargetContainerName = "SecretManager", JoinType = "INNER", JoinConditions = [] }
        };

        var result = RecordQueryValidator.ValidateShape(null, joins, NullLogger<RecordQueryValidatorTests>.Instance);

        result.IsSuccess.ShouldBeFalse();
    }
}

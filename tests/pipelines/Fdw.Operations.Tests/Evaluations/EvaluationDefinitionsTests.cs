using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Operations.Abstractions.Results;

namespace Fdw.Operations.Tests.Evaluations;

/// <summary>
/// Tests for reading a stored evaluation (FDW-3936). The rule checks (unknown field, unknown consequence, an Alert without a policy, a Notify without rules) run after the type
/// resolves, and this project defines no evaluation type, so they are proved in the first stories that add one (FDW-3864, FDW-3865).
/// </summary>
public sealed class EvaluationDefinitionsTests
{
    private static EvaluationRuleConfiguration Rule(int ordinal, string escalation, string? policy = null) =>
        new()
        {
            Id = Guid.NewGuid(), Ordinal = ordinal, Escalation = escalation, EscalationPolicy = policy,
            FilterGroups =
            [
                new EvaluationFilterGroupConfiguration
                {
                    Id = Guid.NewGuid(), Operator = "All", Ordinal = 1,
                    Conditions = [new EvaluationFilterConditionConfiguration { Id = Guid.NewGuid(), FieldName = "consecutiveFailures", Operator = "GreaterThanOrEqual", Value = "3", DataType = "Int64", Ordinal = 1 }],
                },
            ],
        };

    private static EvaluationImplementationConfiguration Stored(string implementation, string kind, params EvaluationRuleConfiguration[] rules) =>
        new() { Id = Guid.NewGuid(), Name = "FailureRule", Domain = "Evaluation", Implementation = implementation, SubjectKind = kind, IsEnabled = true, Rules = [.. rules] };

    private static EvaluationImplementationConfiguration WaitsWith(string op) => new()
    {
        Id = Guid.NewGuid(), Name = "Waits", Domain = "Evaluation", Implementation = "ServerWaits", SubjectKind = "Server", IsEnabled = true,
        Rules =
        [
            new EvaluationRuleConfiguration
            {
                Id = Guid.NewGuid(), Ordinal = 1, Escalation = "Alert", EscalationPolicy = "Ops",
                FilterGroups =
                [
                    new EvaluationFilterGroupConfiguration
                    {
                        Id = Guid.NewGuid(), Operator = "All", Ordinal = 1,
                        Conditions = [new EvaluationFilterConditionConfiguration { Id = Guid.NewGuid(), FieldName = "waitingRuns", Operator = op, Value = "3", DataType = "Int64", Ordinal = 1 }],
                    },
                ],
            },
        ],
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void AConditionWhoseComparisonTheFieldDoesNotAcceptIsRefusedAndOneItAcceptsIsRead()
    {
        EvaluationDefinitions.From(WaitsWith("Contains"), NullLogger.Instance).IsFailure.ShouldBeTrue();
        EvaluationDefinitions.From(WaitsWith("IsNull"), NullLogger.Instance).IsFailure.ShouldBeTrue();
        EvaluationDefinitions.From(WaitsWith("GreaterThanOrEqual"), NullLogger.Instance).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void AnUnknownEvaluationTypeIsRefused()
    {
        EvaluationDefinitions.From(Stored("NoSuchType", "Pipeline", Rule(1, "Alert", "Ops")), NullLogger.Instance).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public void AnUnknownEvaluationTypeWritesItsLine()
    {
        var logger = new CapturingLogger();

        EvaluationDefinitions.From(Stored("NoSuchType", "Pipeline", Rule(1, "Alert", "Ops")), logger).IsFailure.ShouldBeTrue();

        logger.Entries.ShouldHaveSingleItem().Event.Name.ShouldBe(OperationsResultCodes.ByName("EvaluationTypeUnknown").Code);
    }
}

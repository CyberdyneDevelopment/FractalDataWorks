using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Fields;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Evaluations;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations.PipelineRuns;

/// <summary>
/// The PipelineRun evaluation type (FDW-3864, FDW-9496): how a pipeline's runs have been ending, the runs in a row that ended with an outcome the evaluation counts, judged when
/// each real run ends. A failure that is transient (a dependency that could not be reached) is not counted.
/// </summary>
[Implementation(typeof(EvaluationTypes), "PipelineRun")]
public sealed class PipelineRunEvaluationType
    : EvaluationTypeOptionBase<PipelineRun, PipelineRunEvaluator, PipelineRunEvaluatorFactory, PipelineRunEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="PipelineRunEvaluationType"/> class.</summary>
    public PipelineRunEvaluationType()
        : base(
            "PipelineRun",
            "Pipeline run failures",
            "How a pipeline's runs have been ending: the runs in a row that ended with an outcome the evaluation counts.",
            judges: ["PipelineRun"],
            fields: PipelineRunEvaluator.Fields,
            configurationFields:
            [
                new EvaluationConfigurationField(
                    nameof(PipelineRunEvaluationConfiguration.Outcomes), typeof(string), true,
                    "The outcomes of a run the evaluation counts as a failure, at least one. None is assumed.",
                    [.. PipelineRunOutcomes.All().Where(outcome => outcome.IsCounted).Select(outcome => outcome.Name)],
                    ConfigurationFieldKinds.ByName("ValueList"), [], null),
            ])
    {
    }

    /// <inheritdoc/>
    /// <remarks>Attached at Pipeline only.</remarks>
    public override bool CanAttachAt(IEvaluationSubjectKind kind) => string.Equals(kind.Name, "Pipeline", StringComparison.Ordinal);

    /// <inheritdoc/>
    /// <remarks>Outcomes is stated as the names of the outcomes (FDW-9546), each a child row of its own; every other member is read as the base reads it.</remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected override Result ReadMember(PipelineRunEvaluationConfiguration configuration, EvaluationConfigurationField field, JsonElement value, string evaluation, ILogger logger)
    {
        if (!string.Equals(field.Name, nameof(PipelineRunEvaluationConfiguration.Outcomes), StringComparison.Ordinal))
        {
            return base.ReadMember(configuration, field, value, evaluation, logger);
        }

        var outcomes = ReadTexts(field, value, evaluation, logger);
        if (!outcomes.HasSucceeded(out var outcomesValue) || outcomesValue is not { } names)
        {
            return outcomes.PassUp();
        }

        configuration.Outcomes = [.. names.Select(outcome => new PipelineRunEvaluationOutcomeConfiguration { Id = Guid.CreateVersion7(), Outcome = outcome })];
        return Result.Succeeded();
    }

    /// <inheritdoc/>
    /// <remarks>Outcomes is written as the names of the outcomes, as a request states them.</remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected override Result<JsonNode?> WriteMember(PipelineRunEvaluationConfiguration configuration, EvaluationConfigurationField field, ILogger logger)
        => string.Equals(field.Name, nameof(PipelineRunEvaluationConfiguration.Outcomes), StringComparison.Ordinal)
            ? Result<JsonNode?>.Succeeded(new JsonArray([.. configuration.Outcomes.Select(outcome => JsonValue.Create(outcome.Outcome))]))
            : base.WriteMember(configuration, field, logger);
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Fields;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations.QualityInReferenceSet;

/// <summary>The InReferenceSet quality evaluation type (FDW-9497): Rows whose field is not one of the allowed values break the check.</summary>
/// <remarks>
/// Each allowed value can carry a description of its own, owned by the evaluation (<see cref="QualityInReferenceSetValueDescriptionType"/>), as a 1.8.0 quality rule's
/// reference values did: the evaluation provider writes, fills, removes and searches them through <see cref="IDescribesItsChildren"/>.
/// </remarks>
[Implementation(typeof(EvaluationTypes), "QualityInReferenceSet")]
public sealed class QualityInReferenceSetEvaluationType
    : QualityEvaluationTypeBase<QualityInReferenceSetEvaluator, QualityInReferenceSetEvaluatorFactory, QualityInReferenceSetEvaluationConfiguration>, IDescribesItsChildren
{
    /// <summary>Initializes a new instance of the <see cref="QualityInReferenceSetEvaluationType"/> class.</summary>
    public QualityInReferenceSetEvaluationType()
        : base(
            "QualityInReferenceSet",
            "Field in reference set",
            "Rows whose field is not one of the allowed values break the check.",
            QualityInReferenceSetEvaluator.Fields,
            [
                new EvaluationConfigurationField(nameof(QualityInReferenceSetEvaluationConfiguration.FieldName), typeof(string), true, "The field the check reads.", []),
                new EvaluationConfigurationField(nameof(QualityInReferenceSetEvaluationConfiguration.Values), typeof(string), true, "The values the field may hold, at least one.", [], ConfigurationFieldKinds.ByName("ValueList"), [], null),
            ])
    {
    }

    /// <inheritdoc/>
    public string ChildDescriptionType => QualityInReferenceSetValueDescriptionType.OptionName;

    /// <inheritdoc/>
    /// <remarks>A value's name is the value itself: it has no other.</remarks>
    public IReadOnlyList<OwnedDescription> ChildTexts(IEvaluationImplementationConfiguration configuration) =>
        configuration is QualityInReferenceSetEvaluationConfiguration own
            ? [.. own.Values.Select(value => new OwnedDescription(value.Id, value.Value, value.Description))]
            : [];

    /// <inheritdoc/>
    public void FillChildTexts(IEvaluationImplementationConfiguration configuration, IReadOnlyDictionary<Guid, string> texts)
    {
        if (configuration is not QualityInReferenceSetEvaluationConfiguration own)
        {
            return;
        }

        foreach (var value in own.Values)
        {
            if (texts.TryGetValue(value.Id, out var text))
            {
                value.Description = text;
            }
        }
    }

    /// <inheritdoc/>
    /// <remarks>A value is the one it was when it is the same text, compared ordinally; each stored value is kept once.</remarks>
    public void KeepChildren(IEvaluationImplementationConfiguration configured, IEvaluationImplementationConfiguration stored)
    {
        if (configured is not QualityInReferenceSetEvaluationConfiguration built || stored is not QualityInReferenceSetEvaluationConfiguration held)
        {
            return;
        }

        var unkept = held.Values.ToList();
        foreach (var value in built.Values)
        {
            var was = unkept.Find(old => string.Equals(old.Value, value.Value, StringComparison.Ordinal));
            if (was is null)
            {
                continue;
            }

            unkept.Remove(was);
            value.Id = was.Id;
            value.Description = was.Description;
        }
    }

    /// <inheritdoc/>
    /// <remarks>Values is stated as the allowed values themselves (FDW-9546), each a child row of its own; a replace keeps the Id of a value it keeps (KeepChildren).</remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected override Result ReadMember(QualityInReferenceSetEvaluationConfiguration configuration, EvaluationConfigurationField field, JsonElement value, string evaluation, ILogger logger)
    {
        if (!string.Equals(field.Name, nameof(QualityInReferenceSetEvaluationConfiguration.Values), StringComparison.Ordinal))
        {
            return base.ReadMember(configuration, field, value, evaluation, logger);
        }

        var values = ReadTexts(field, value, evaluation, logger);
        if (!values.HasSucceeded(out var textsValue) || textsValue is not { } texts)
        {
            return values.PassUp();
        }

        configuration.Values = [.. texts.Select(text => new QualityInReferenceSetEvaluationValueConfiguration { Id = Guid.CreateVersion7(), Value = text })];
        return Result.Succeeded();
    }

    /// <inheritdoc/>
    /// <remarks>Values is written as the allowed values, as a request states them.</remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected override Result<JsonNode?> WriteMember(QualityInReferenceSetEvaluationConfiguration configuration, EvaluationConfigurationField field, ILogger logger)
        => string.Equals(field.Name, nameof(QualityInReferenceSetEvaluationConfiguration.Values), StringComparison.Ordinal)
            ? Result<JsonNode?>.Succeeded(new JsonArray([.. configuration.Values.Select(allowed => JsonValue.Create(allowed.Value))]))
            : base.WriteMember(configuration, field, logger);
}

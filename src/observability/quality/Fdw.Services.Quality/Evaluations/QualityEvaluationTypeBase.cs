using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Services.Quality.Abstractions.TypeCollections.QualitySeverityTypeOptions;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>
/// Base of the Quality evaluation types (FDW-9497). Each judges a read of a data set, is attached at a data set, and is one check of its rows: an evaluation of one is
/// run, and its verdict kept, by the evaluation run routes (FDW-9867).
/// </summary>
/// <typeparam name="TEvaluator">The type's evaluator.</typeparam>
/// <typeparam name="TFactory">The type's factory.</typeparam>
/// <typeparam name="TConfiguration">The type's configuration.</typeparam>
public abstract class QualityEvaluationTypeBase<TEvaluator, TFactory, TConfiguration>
    : EvaluationTypeOptionBase<DataSetRead, TEvaluator, TFactory, TConfiguration>, IQualityEvaluationType
    where TEvaluator : IQualityEvaluator
    where TFactory : class, IEvaluatorFactory<TEvaluator, TConfiguration>
    where TConfiguration : class, IQualityEvaluationConfiguration, new()
{
    /// <summary>Initializes a new instance of the <see cref="QualityEvaluationTypeBase{TEvaluator, TFactory, TConfiguration}"/> class.</summary>
    /// <param name="name">The evaluation type's name.</param>
    /// <param name="displayName">The name the console shows.</param>
    /// <param name="description">What it checks.</param>
    /// <param name="fields">What it measures.</param>
    /// <param name="configurationFields">Its own settings, besides the severity.</param>
    protected QualityEvaluationTypeBase(
        string name,
        string displayName,
        string description,
        IReadOnlyList<EvaluationField> fields,
        IReadOnlyList<EvaluationConfigurationField> configurationFields)
        : base(name, displayName, description, judges: ["DataSetRead"], fields, configurationFields: [SeverityField, .. configurationFields])
    {
    }

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> DeclaredDefaults => QualityEvaluationPermissions.Defaults;

    private static EvaluationConfigurationField SeverityField => new(
        nameof(IQualityEvaluationConfiguration.Severity), typeof(string), true,
        $"The severity of what the check finds. These severities stop processing: {string.Join(", ", QualitySeverityTypes.All().Where(severity => severity.BlocksProcessing).Select(severity => severity.Name).OrderBy(severity => severity, StringComparer.Ordinal))}.",
        [.. QualitySeverityTypes.All().Select(severity => severity.Name).OrderBy(severity => severity, StringComparer.Ordinal)]);
}

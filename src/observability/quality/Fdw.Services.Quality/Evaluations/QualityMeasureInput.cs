using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>What a quality evaluation type takes its measure from (FDW-3935).</summary>
/// <param name="EvaluationName">The evaluation, for a failure message.</param>
/// <param name="Parameters">The parameters the evaluation states, by name (see <c>EvaluationParameterReader</c>).</param>
/// <param name="Rows">The rows of the data set, each by field name.</param>
/// <param name="Logger">The logger a refused measure is written to.</param>
/// <param name="RegexTimeout">How long one pattern match may take. Stated by the caller from configuration; a pattern that takes longer counts as not matching.</param>
public sealed record QualityMeasureInput(
    string EvaluationName, IReadOnlyDictionary<string, object?> Parameters, IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows, TimeSpan RegexTimeout, ILogger Logger);

using System;
using Fdw.Services.Quality.Evaluations;

namespace Fdw.Services.Quality.Checks;

/// <summary>A check on a data set: an evaluation of a Quality type and one data set it is attached to. An evaluation on several data sets is one of these for each.</summary>
/// <param name="Configuration">The evaluation's configuration.</param>
/// <param name="Type">Its Quality type.</param>
/// <param name="DataSetId">The data set it checks here.</param>
/// <param name="DataSetName">That data set's name.</param>
public sealed record QualityCheckTarget(IQualityEvaluationConfiguration Configuration, IQualityEvaluationType Type, Guid DataSetId, string DataSetName);

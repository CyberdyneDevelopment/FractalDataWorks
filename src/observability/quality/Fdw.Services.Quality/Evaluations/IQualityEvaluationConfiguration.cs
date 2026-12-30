using Fdw.Operations.Configuration;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>The configuration of an evaluation of a Quality type (FDW-9497): every one states the severity of what it finds.</summary>
public interface IQualityEvaluationConfiguration : IEvaluationImplementationConfiguration
{
    /// <summary>Gets the severity of what the check finds, an option of <c>QualitySeverityTypes</c>.</summary>
    string Severity { get; }

    /// <summary>Gets the field the check reads; none for a check of the data set's rows as a whole.</summary>
    string? FieldName => null;
}

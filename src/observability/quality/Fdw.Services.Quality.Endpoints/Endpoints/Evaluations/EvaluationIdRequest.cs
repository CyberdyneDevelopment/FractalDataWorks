using System;

namespace Fdw.Services.Quality.Endpoints;

/// <summary>A request about one evaluation, chosen by its Id.</summary>
public class EvaluationIdRequest
{
    /// <summary>Gets or sets the evaluation.</summary>
    public Guid Id { get; set; }
}

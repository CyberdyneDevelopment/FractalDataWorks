using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>An evaluation type that checks the rows of a data set (FDW-9497), so an evaluation of it can be run and its verdict kept (FDW-9867).</summary>
public interface IQualityEvaluationType : IEvaluationType
{
}

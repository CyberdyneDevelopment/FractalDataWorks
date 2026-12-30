using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Web.Analytics.Clients.Models;

namespace Fdw.Web.Analytics.Clients;

/// <summary>
/// Service for tracking and reporting calculation analytics.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IAnalyticsService
{
    /// <summary>
    /// Records a calculation execution.
    /// </summary>
    Task<Result> RecordExecution(CalculationExecutionRecord record, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets analytics for a time period.
    /// </summary>
    Task<Result<AnalyticsResponse>> GetAnalytics(AnalyticsRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets top calculations by usage.
    /// </summary>
    Task<Result<TopCalculationsResponse>> GetTopCalculations(TopCalculationsRequest request, CancellationToken cancellationToken = default);
}

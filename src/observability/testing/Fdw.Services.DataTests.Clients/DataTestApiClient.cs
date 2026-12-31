using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.DataTests.Clients.Models;
using Fdw.Web.Clients.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.DataTests.Clients;

/// <summary>
/// API client of the data test routes (FDW-9927). A host answers for the signed-in caller, in their tenant.
/// </summary>
public class DataTestApiClient : ApiClientBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DataTestApiClient"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    public DataTestApiClient(HttpClient httpClient, ILogger<DataTestApiClient> logger)
        : base(httpClient, logger)
    {
    }

    /// <summary>Saves a suite under its name: a suite of that name gets a new version, otherwise it is created.</summary>
    /// <param name="request">The suite.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result holding the steps no keyword reads.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<SaveDataTestSuiteResponse>> SaveSuite(SaveDataTestSuiteRequest request, CancellationToken ct = default)
        => Post<SaveDataTestSuiteRequest, SaveDataTestSuiteResponse>($"data-tests/suites/{Uri.EscapeDataString(request.Name)}", request, ct);

    /// <summary>Submits a run of a saved suite. The host answers before the run ends.</summary>
    /// <param name="suiteName">The suite's name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result holding the run's id.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<SubmitDataTestRunResponse>> SubmitRun(string suiteName, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(suiteName);
        return Post<SubmitDataTestRunRequest, SubmitDataTestRunResponse>(
            $"data-tests/suites/{Uri.EscapeDataString(suiteName)}/runs", new SubmitDataTestRunRequest { Name = suiteName }, ct);
    }

    /// <summary>Reads a run, running or ended.</summary>
    /// <param name="runId">The run's id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result holding each scenario and step recorded so far.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<DataTestRunResponse>> GetRun(Guid runId, CancellationToken ct = default)
        => Get<DataTestRunResponse>($"data-tests/runs/{runId:D}", ct);

    /// <summary>Cancels a run that has not ended, on the host that holds it. Requires <c>datatests:execute</c>.</summary>
    /// <param name="runId">The run's id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result that is a success when the host accepted the cancel.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result> CancelRun(Guid runId, CancellationToken ct = default)
        => Post($"data-tests/runs/{runId:D}/cancel", ct);
}

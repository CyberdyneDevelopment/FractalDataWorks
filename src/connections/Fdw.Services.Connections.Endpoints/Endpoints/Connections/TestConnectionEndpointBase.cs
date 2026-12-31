using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Endpoints.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;

namespace Fdw.Services.Connections.Endpoints;

/// <summary>
/// Endpoint that tests connectivity to a configured connection by name.
/// Actually opens the connection and records a health check entry in conn.ConnectionHealthCheck through the Host-scoped
/// <see cref="IConnectionHealthRecords"/> writer (FDW-9639): the record is written after the test has answered.
/// </summary>
public abstract class TestConnectionEndpointBase : Endpoint<TestConnectionRequest, TestConnectionResponse>
{
    private readonly IAdministeredConnectionProvider _connectionProvider;
    private readonly IConnectionConfigurationProvider _configProvider;
    private readonly IConnectionHealthRecords _healthRecords;
    private readonly IAuthenticationContextAccessor _accessor;
    private readonly ILogger<TestConnectionEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="TestConnectionEndpointBase"/> class.</summary>
    /// <param name="connectionProvider">Builds the connection to test.</param>
    /// <param name="configProvider">Reads the connection's durable id, which its record is kept under.</param>
    /// <param name="healthRecords">Records the test in the connection's health history, after the test has answered.</param>
    /// <param name="accessor">The caller's context: the tenant the record is kept under.</param>
    /// <param name="logger">The logger.</param>
    protected TestConnectionEndpointBase(
        IAdministeredConnectionProvider connectionProvider,
        IConnectionConfigurationProvider configProvider,
        IConnectionHealthRecords healthRecords,
        IAuthenticationContextAccessor accessor,
        ILogger<TestConnectionEndpointBase> logger)
    {
        _connectionProvider = connectionProvider;
        _configProvider = configProvider;
        _healthRecords = healthRecords;
        _accessor = accessor;
        _logger = logger ?? NullLogger<TestConnectionEndpointBase>.Instance;
    }

    /// <summary>Configures the endpoint route, policies, and OpenAPI metadata.</summary>
    public override void Configure()
    {
        Post("/connections/{Name}/test");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("connections:read");
#endif
        Summary(s =>
        {
            s.Summary = "Test a connection";
            s.Description = "Tests connectivity to a configured connection by name and persists the result.";
        });
    }

    /// <summary>Tests the named connection and returns a success or failure response.</summary>
    public override async Task HandleAsync(TestConnectionRequest req, CancellationToken ct)
    {
        var getResult = await _connectionProvider.Get(req.Name, ct).ConfigureAwait(false);

        if (!getResult.HasSucceeded(out var connection) || connection is null)
        {
            var response = new TestConnectionResponse
            {
                Name = req.Name,
                Success = false,
                Message = getResult.IsFailure || getResult.IsCancelled ? getResult.FailureReason().Message : getResult.CurrentMessage ?? string.Empty,
                Code = CodeOf(getResult.WithoutValue()),
            };

            // 2.0 (FDW-5420): the status is the result's, so a cancelled lookup answers 499 and not 200.
            await Send.ResponseAsync(response, ResultHttpStatusMapper.Map(getResult, HttpContext).StatusCode, ct).ConfigureAwait(false);
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        var testResult = await connection.TestConnection(ct).ConfigureAwait(false);
        stopwatch.Stop();

        var success = testResult.IsSuccess;
        var message = testResult.IsFailure || testResult.IsCancelled ? testResult.FailureReason().Message : "Connection successful";
        var responseTimeMs = (int)stopwatch.ElapsedMilliseconds;

        await RecordHealthCheck(req.Name, success, responseTimeMs, success ? null : message, ct).ConfigureAwait(false);

        await Send.ResponseAsync(new TestConnectionResponse
        {
            Name = req.Name,
            Success = success,
            Message = message,
            Code = success ? null : CodeOf(testResult),
        }, success ? StatusCodes.Status200OK : ResultHttpStatusMapper.Map(testResult, HttpContext).StatusCode, ct).ConfigureAwait(false);
    }

    // The code a problem answer gives for the same failure.
    private string? CodeOf(Result failure) => ResultHttpStatusMapper.Map(failure, HttpContext).Response.Extensions["code"] as string;

    /// <summary>
    /// Queues the test's entry for conn.ConnectionHealthCheck on <see cref="IConnectionHealthRecords"/> (FDW-9639), under the caller's tenant. A failure to write it
    /// is logged by the writer and does not affect the test response. The probe result is NOT written back onto the connection configuration — health status is
    /// state, not versioned config (FDW-623).
    /// </summary>
    private async Task RecordHealthCheck(string connectionName, bool isHealthy, int responseTimeMs, string? errorMessage, CancellationToken ct)
    {
        var configResult = await _configProvider.Get(connectionName, ct).ConfigureAwait(false);

        if (!configResult.HasSucceeded(out var configValue) || configValue is null)
        {
            // The test is the answer, and its history entry does not change it.
            configResult.PassUp().LogAndEnd(reason => ConnectionEndpointLog<TestConnectionEndpointBase>.HealthCheckNotRecorded(_logger, connectionName, reason.Message));
            return;
        }

        await _healthRecords.Record(
            new ConnectionHealthCheckEntry(configValue.Id, connectionName, isHealthy, responseTimeMs, errorMessage, _accessor.Current?.ActiveTenantId),
            ct).ConfigureAwait(false);
        ConnectionEndpointLog<TestConnectionEndpointBase>.HealthCheckQueued(_logger, connectionName, isHealthy);
    }
}

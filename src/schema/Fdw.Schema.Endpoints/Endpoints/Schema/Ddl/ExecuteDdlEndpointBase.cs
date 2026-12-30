using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Messages;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Schema.Clients.Models;
using Fdw.Web.RestEndpoints.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Schema.Endpoints.Ddl;

/// <summary>
/// Abstract base endpoint for executing DDL statements (e.g., creating tables) on a connection.
/// Implementers must override <see cref="ExecuteDdl"/> to provide the actual DDL execution logic.
/// </summary>
/// <remarks>
/// This base class handles request validation, error handling, and HTTP response formatting.
/// Subclasses implement connection resolution and DDL execution using the appropriate command types.
/// </remarks>
public abstract class ExecuteDdlEndpointBase : Endpoint<ExecuteDdlRequest, ExecuteDdlResponse>
{
    private readonly ILogger<ExecuteDdlEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExecuteDdlEndpointBase"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    protected ExecuteDdlEndpointBase(ILogger<ExecuteDdlEndpointBase>? logger = null)
    {
        _logger = logger ?? NullLogger<ExecuteDdlEndpointBase>.Instance;
    }

    /// <summary>
    /// Gets the route for this endpoint. Default is "/connections/{Name}/execute-ddl".
    /// </summary>
    protected virtual string Route => "/connections/{Name}/execute-ddl";

    /// <summary>
    /// Gets the policy name for authorization. Default is "schema:write".
    /// </summary>
    protected virtual string PolicyName => "schema:write";

    /// <summary>Configures the endpoint route, policies, and OpenAPI metadata.</summary>
    public override void Configure()
    {
        Post(Route);
#if DEVELOP
        AllowAnonymous();
#else
        Policies(PolicyName);
#endif
        Summary(s =>
        {
            s.Summary = "Execute DDL";
            s.Description = "Creates a table on the specified connection using safe, parameterized DDL execution.";
        });

        OnBeforeConfiguring();
    }

    /// <summary>
    /// Virtual hook called at the end of <see cref="Configure"/>.
    /// Override to add additional endpoint configuration.
    /// </summary>
    protected virtual void OnBeforeConfiguring()
    {
    }

    /// <summary>
    /// Handles the request by validating input and executing DDL.
    /// </summary>
    public override async Task HandleAsync(ExecuteDdlRequest req, CancellationToken ct)
    {
        SchemaEndpointLog<ExecuteDdlEndpointBase>.DiscoveringSchema(_logger, req.Name);

        if (string.IsNullOrWhiteSpace(req.TableName))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(SchemaEndpointLog<ExecuteDdlEndpointBase>.ExecuteDdlTablenameIsRequired(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        if (req.Columns.Count == 0)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(SchemaEndpointLog<ExecuteDdlEndpointBase>.ExecuteDdlAtLeastOneColumnIs(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        if (RefuseIncompleteColumn(req) is { } incomplete)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(incomplete), HttpContext)).ConfigureAwait(false);
            return;
        }

        try
        {
            var result = await ExecuteDdl(req, ct).ConfigureAwait(false);

            if (result.IsSuccess)
            {
                await Send.OkAsync(new ExecuteDdlResponse
                {
                    Success = true,
                    Message = $"Table '{req.TableName}' created successfully"
                }, ct).ConfigureAwait(false);
            }
            else
            {
                var (statusCode, problem) = ResultHttpStatusMapper.Map(result, HttpContext);
                await Send.ResponseAsync(new ExecuteDdlResponse
                {
                    Success = false,
                    Message = result.CurrentMessage ?? string.Empty,
                    Code = problem.Extensions["code"] as string,
                }, statusCode, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            SchemaEndpointLog<ExecuteDdlEndpointBase>.SchemaOperationFailed(_logger, ex, "execute-ddl", req.Name);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(SchemaEndpointLog<ExecuteDdlEndpointBase>.ExecuteDdlFaulted(_logger)), HttpContext)).ConfigureAwait(false);
        }
    }

    // A column states its name and its type, and a column that does not is refused by name: no type is assumed for it (FDW-3617).
    [ReturnsResultCodeRange(21010, 21011)]
    private IGenericMessage? RefuseIncompleteColumn(ExecuteDdlRequest req)
    {
        foreach (var column in req.Columns)
        {
            if (string.IsNullOrWhiteSpace(column.Name))
                return SchemaEndpointLog<ExecuteDdlEndpointBase>.ExecuteDdlColumnNameRequired(_logger);

            if (string.IsNullOrWhiteSpace(column.SqlType))
                return SchemaEndpointLog<ExecuteDdlEndpointBase>.ExecuteDdlColumnTypeRequired(_logger, column.Name);
        }

        return null;
    }

    /// <summary>
    /// Executes the DDL operation for the specified request.
    /// Implementers build the command with <see cref="ExecuteDdlCommands"/> and run it through
    /// <c>ISchemaDdlService</c>, which finds the connection and its type: the endpoint holds no SQL and names no engine (FDW-3617).
    /// </summary>
    /// <param name="request">The DDL execution request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result indicating success or failure of the DDL execution.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result> ExecuteDdl(ExecuteDdlRequest request, CancellationToken ct);
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Configuration;
using Fdw.Operations.Abstractions.Escalation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Pagination;
using Fdw.Results;

namespace Fdw.Operations.Endpoints.Escalation;

/// <summary>
/// Abstract endpoint that lists all escalation policies.
/// </summary>
public abstract class ListEscalationPoliciesEndpointBase : EndpointWithoutRequest<IReadOnlyList<EscalationPolicyResponse>>
{
    private readonly IEscalationService _escalationService;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListEscalationPoliciesEndpointBase"/> class.
    /// </summary>
    /// <param name="escalationService">The escalation service.</param>
    /// <param name="logger">The logger instance.</param>
    protected ListEscalationPoliciesEndpointBase(
        IEscalationService escalationService,
        ILogger<ListEscalationPoliciesEndpointBase>? logger)
    {
        _escalationService = escalationService;
        _logger = logger ?? NullLogger<ListEscalationPoliciesEndpointBase>.Instance;
    }

    /// <summary>Configures the endpoint route, policies, and OpenAPI metadata.</summary>
    public override void Configure()
    {
        Get("/escalation/policies");
        Policies("datasets:write");
        Summary(s =>
        {
            s.Summary = "List escalation policies";
            s.Description = "Every escalation policy, enabled or not. ?q= finds text in the name only, as ?match= says: this list's permission does not read " +
                "escalation policy descriptions and the list shows none; ?id= keeps those ids.";
        });
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or additional endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint() { }

    /// <summary>Lists all escalation policies.</summary>
    public override async Task HandleAsync(CancellationToken ct)
    {
        OperationsEndpointLog.ListingEscalationPolicies(_logger);

        try
        {
            var result = await Selected(ct).ConfigureAwait(false);

            if (!result.IsSuccess)
            {
                OperationsEndpointLog.ListEscalationPoliciesFailed(_logger, result.CurrentMessage!);
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
                return;
            }

            var policies = (result.Value ?? [])
                .Select(EscalationMapper.ToDto)
                .ToList();

            OperationsEndpointLog.EscalationPoliciesFound(_logger, policies.Count);
            await Send.OkAsync(policies, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            OperationsEndpointLog.ListEscalationPoliciesFailed(_logger, ex.Message);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(GenericResult.Failure(OperationsEndpointLog.ListEscalationPoliciesFaulted(_logger)), HttpContext)).ConfigureAwait(false);
        }
    }

    // The policies the request selects: ?q= finds text in a policy's name only, since this list's permission does not read escalation policy descriptions and
    // the list shows none (FDW-8147); ?match= says how; ?id= keeps those ids. A search the request states wrongly is refused before anything is read.
    private async Task<IGenericResult<IReadOnlyList<IEscalationPolicy>>> Selected(CancellationToken ct)
    {
        var search = ListSearch.Parse(HttpContext, _logger);
        return search.IsFailure || search.Value is not { } asked
            ? search.ToNewResult<IReadOnlyList<IEscalationPolicy>>()
            : await _escalationService.GetPolicies(asked.Filter([nameof(DomainConfiguration.Name)], nameof(DomainConfiguration.Id)), ct).ConfigureAwait(false);
    }
}

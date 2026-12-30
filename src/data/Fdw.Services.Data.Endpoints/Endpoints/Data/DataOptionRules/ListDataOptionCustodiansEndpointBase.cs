using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Abstractions.DataConfigurationRules;
using Fdw.Services.Data.Clients.Models;
using Fdw.Web.Endpoints.Contracts;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// <c>POST /data-option-custodians/search</c> (datastores:write), FDW-6339. Lists a page of the people who hold datastores:write, who may be a data option rule's custodian.
/// Built by FDW-6489: the holders and their names come from the names directory; the search keeps the names that contain the text, without regard to case.
/// </summary>
public abstract class ListDataOptionCustodiansEndpointBase : DataOptionRuleServiceEndpointBase<ListDataOptionCustodiansRequest, PaginatedResponse<DataOptionCustodianPayload>>
{
    private readonly IDataConfigurationRuleNames _names;

    /// <summary>Initializes a new instance of the <see cref="ListDataOptionCustodiansEndpointBase"/> class.</summary>
    /// <param name="logger">The logger of the concrete endpoint.</param>
    /// <param name="names">The names directory.</param>
    protected ListDataOptionCustodiansEndpointBase(ILogger<ListDataOptionCustodiansEndpointBase>? logger, IDataConfigurationRuleNames names)
        : base(logger)
    {
        _names = names;
    }

    /// <inheritdoc />
    protected override string RouteName => "ListDataOptionCustodians";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<PaginatedResponse<DataOptionCustodianPayload>>> Run(ListDataOptionCustodiansRequest request, CancellationToken cancellationToken)
    {
        var window = await Window(request.Page, request.PageSize, cancellationToken).ConfigureAwait(false);
        if (!window.HasSucceeded(out var windowValue) || windowValue is null)
            return window.PassUp<PaginatedResponse<DataOptionCustodianPayload>>();

        var holders = await _names.Custodians(cancellationToken).ConfigureAwait(false);
        if (!holders.HasSucceeded(out var holdersValue) || holdersValue is null)
            return holders.PassUp<PaginatedResponse<DataOptionCustodianPayload>>();

        var matching = holdersValue
            .Where(holder => string.IsNullOrEmpty(request.Search) || holder.Value.Contains(request.Search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(holder => holder.Value, StringComparer.OrdinalIgnoreCase)
            .ThenBy(holder => holder.Key)
            .Select(holder => new DataOptionCustodianPayload { UserId = holder.Key, Name = holder.Value })
            .ToList();
        return Result<PaginatedResponse<DataOptionCustodianPayload>>.Succeeded(PaginatedResponse<DataOptionCustodianPayload>.Create([.. matching.Skip(windowValue.Skip).Take(windowValue.Take)], windowValue.Page, windowValue.Take, matching.Count));
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/data-option-custodians/search");
        Policies("datastores:write");
        Summary(s =>
        {
            s.Summary = "List who may be a custodian";
            s.Description = "Lists a page of the people who hold datastores:write, who may be a data option rule's custodian.";
        });
        ConfigureEndpoint();
    }
}

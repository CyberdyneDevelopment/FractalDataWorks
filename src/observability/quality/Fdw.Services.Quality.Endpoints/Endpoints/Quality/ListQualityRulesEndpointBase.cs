using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Quality;
using Fdw.Services.Quality.Configuration;
using Microsoft.AspNetCore.Http;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Pagination;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;

namespace Fdw.Services.Quality.Endpoints;

/// <summary>Endpoint that lists quality rules, optionally filtered by DataSet name.</summary>
public abstract class ListQualityRulesEndpointBase : Endpoint<DataSetQueryRequest, List<QualityRuleDto>>
{
    private readonly IQualityRuleConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="ListQualityRulesEndpointBase"/> class.</summary>
    /// <param name="provider">The configuration provider for quality and catalog data.</param>
    protected ListQualityRulesEndpointBase(IQualityRuleConfigurationProvider provider)
    {
        _provider = provider;
    }

    /// <summary>Gets the resource name used in the endpoint route.</summary>
    protected virtual string ResourceName => "quality/rules";

    /// <summary>Gets the authorization policy required for read operations.</summary>
    protected virtual string ReadPolicy => "quality/rules:read";

    /// <summary>Configures the endpoint route, policies, and OpenAPI metadata.</summary>
    public override void Configure()
    {
        Get($"/{ResourceName}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ReadPolicy);
#endif
        Summary(s =>
        {
            s.Summary = "List quality rules";
            s.Description = "Returns the quality rules, optionally of one DataSet. ?q= finds text in the name, the description and the descriptions of the " +
                "reference values, as far as the DescriptionSearchReach setting reaches, in the one query that reads the rules; ?match= says how the text is " +
                "compared; ?id= keeps those ids.";
        });
    }

    /// <summary>Retrieves all quality rules, optionally filtering by DataSet name when provided.</summary>
    public override async Task HandleAsync(DataSetQueryRequest req, CancellationToken ct)
    {
        var result = await Selected(ct).ConfigureAwait(false);

        if (result.IsFailure)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (result.Value is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        IEnumerable<IQualityRuleImplementationConfiguration> rules = result.Value;

        if (!string.IsNullOrWhiteSpace(req.DataSetName))
        {
            rules = rules.Where(r =>
                string.Equals(r.DataSetName, req.DataSetName, StringComparison.OrdinalIgnoreCase));
        }

        await Send.OkAsync(rules.Select(MapToDto).ToList(), ct).ConfigureAwait(false);
    }

    /// <summary>Maps a QualityRuleImplementationConfiguration to its corresponding DTO.</summary>
    protected virtual QualityRuleDto MapToDto(IQualityRuleImplementationConfiguration config)
    {
        return new QualityRuleDto
        {
            Id = config.Id,
            DataSetName = config.DataSetName,
            FieldName = config.FieldName,
            RuleType = config.RuleType,
            Severity = config.Severity,
            IsEnabled = config.IsEnabled,
            Description = config.Description,
            MinValue = config.MinValue,
            MaxValue = config.MaxValue,
            Pattern = config.Pattern,
            Expression = config.Expression,
            CreatedAt = config.CreateDate
        };
    }

    // The rules the request's search selects, with their own descriptions, in the one query that reads them (FDW-8147); the DataSet is kept after the read, as it
    // is a field of the rule's own row. A search the request states wrongly is refused before anything is read.
    private async Task<IGenericResult<IReadOnlyList<IQualityRuleImplementationConfiguration>>> Selected(CancellationToken ct)
    {
        var search = ListSearch.Parse(HttpContext, Logger);
        return search.IsFailure || search.Value is not { } asked
            ? search.ToNewResult<IReadOnlyList<IQualityRuleImplementationConfiguration>>()
            : await _provider.ReadEvery(asked.Ids, asked.Search, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.Whole, ct).ConfigureAwait(false);
    }
}

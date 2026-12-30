using Fdw.Data.DataSets.Abstractions;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data;
using Fdw.Services.Quality;
using Fdw.Services.Quality.Configuration;
using Microsoft.AspNetCore.Http;
using Fdw.Services.Catalog.Clients.Models;
using Fdw.Services.Tags;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Pagination;

namespace Fdw.Services.Catalog.Endpoints;

/// <summary>Endpoint that lists annotations for a DataSet.</summary>
public abstract class ListDataSetAnnotationsEndpointBase : Endpoint<DataSetAnnotationRequest, List<DataSetAnnotationPayload>>
{
    private readonly IDataSetAnnotationConfigurationProvider _provider;
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly ITagService _tags;

    /// <summary>Initializes a new instance of the <see cref="ListDataSetAnnotationsEndpointBase"/> class.</summary>
    /// <param name="provider">The configuration provider for quality and catalog data.</param>
    /// <param name="dataSets">Used to confirm the named DataSet exists and to find its tags.</param>
    /// <param name="tags">Reads the data set's tags.</param>
    protected ListDataSetAnnotationsEndpointBase(
        IDataSetAnnotationConfigurationProvider provider,
        IDataSetConfigurationProvider dataSets,
        ITagService tags)
    {
        _provider = provider;
        _dataSets = dataSets;
        _tags = tags;
    }

    /// <summary>Gets the authorization policy required for read operations.</summary>
    protected virtual string ReadPolicy => "datastores:read";

    /// <summary>Configures the endpoint route, policies, and OpenAPI metadata.</summary>
    public override void Configure()
    {
        Get("/catalog/datasets/{DataSetName}/annotations");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ReadPolicy);
#endif
        Summary(s =>
        {
            s.Summary = "List DataSet annotations";
            s.Description = "Returns the annotations of a DataSet. ?q= finds text in the name, the description and the descriptions of the fields, as far as " +
                "the DescriptionSearchReach setting reaches, in the one query that reads the annotations; ?match= says how the text is compared; ?id= keeps " +
                "those ids. The list shows no description.";
        });
    }

    /// <summary>Retrieves all annotations for the specified DataSet.</summary>
    public override async Task HandleAsync(DataSetAnnotationRequest req, CancellationToken ct)
    {
        // Whether the data set exists is what the read says, not whether a provider was injected.
        var exists = await _dataSets.Get(req.DataSetName, ct).ConfigureAwait(false);
        if (!exists.HasSucceeded(out var existsValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(exists, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (existsValue is null)
        {
            await Send.ResultAsync(TypedResults.Json(new
            {
                errorCode = "NotFound",
                messages = new[] { $"DataSet '{req.DataSetName}' was not found." }
            }, statusCode: 404)).ConfigureAwait(false);
            return;
        }

        var result = await Selected(ct).ConfigureAwait(false);

        if (!result.HasSucceeded(out var resultValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        var names = await DataSetAnnotationTags.Read(_tags, _dataSets, req.DataSetName, Logger.ForOwner<ListDataSetAnnotationsEndpointBase>(), ct).ConfigureAwait(false);
        if (!names.HasSucceeded(out var namesValue) || namesValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(names, HttpContext)).ConfigureAwait(false);
            return;
        }

        var annotations = resultValue?
            .Where(a => string.Equals(a.DataSetName, req.DataSetName, System.StringComparison.OrdinalIgnoreCase))
            .Select(MapToDto)
            .ToList() ?? [];
        foreach (var annotation in annotations)
        {
            annotation.Tags = namesValue;
        }

        await Send.OkAsync(annotations, ct).ConfigureAwait(false);
    }

    /// <summary>Maps a DataSetAnnotationImplementationConfiguration to its corresponding DTO.</summary>
    protected virtual DataSetAnnotationPayload MapToDto(IDataSetAnnotationImplementationConfiguration config)
    {
        return DataSetAnnotationPayloadMapper.Map(config);
    }

    // The annotations the request's search selects, in the one query that reads them (FDW-8147); no description is read, as the list shows none, and the DataSet
    // is kept after the read. A search the request states wrongly is refused before anything is read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<IDataSetAnnotationImplementationConfiguration>>> Selected(CancellationToken ct)
    {
        var search = ListSearch.Parse(HttpContext, Logger.ForOwner<ListDataSetAnnotationsEndpointBase>());
        return !search.HasSucceeded(out var searchValue) || searchValue is not { } asked
            ? search.PassUp<IReadOnlyList<IDataSetAnnotationImplementationConfiguration>>()
            : await _provider.ReadEvery(asked.Ids, asked.Search, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
    }
}

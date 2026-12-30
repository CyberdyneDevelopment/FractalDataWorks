using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.DataSets.Abstractions;
using Fdw.MessageLogging;
using Fdw.Services.Data;
using Fdw.Services.Quality;
using Fdw.Services.Quality.Configuration;
using Microsoft.AspNetCore.Http;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Catalog.Endpoints;

/// <summary>Endpoint that retrieves a single glossary term by its identifier.</summary>
public abstract class GetGlossaryTermEndpointBase : Endpoint<GlossaryTermIdRequest, GlossaryTermResponse>
{
    private readonly IGlossaryTermConfigurationProvider _provider;
    private readonly ICategoryConfigurationProvider _categories;

    /// <summary>Initializes a new instance of the <see cref="GetGlossaryTermEndpointBase"/> class.</summary>
    /// <param name="provider">The configuration provider for quality and catalog data.</param>
    /// <param name="categories">Reads the Glossary category tree the terms are organised in.</param>
    protected GetGlossaryTermEndpointBase(IGlossaryTermConfigurationProvider provider, ICategoryConfigurationProvider categories)
    {
        _provider = provider;
        _categories = categories;
    }

    /// <summary>Gets the authorization policy required for read operations.</summary>
    protected virtual string ReadPolicy => "datastores:read";

    /// <summary>Configures the endpoint route, policies, and OpenAPI metadata.</summary>
    public override void Configure()
    {
        Get("/catalog/glossary/{Id}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ReadPolicy);
#endif
        Summary(s => s.Summary = "Get glossary term by ID");
    }

    /// <summary>Retrieves a glossary term by its identifier, returning 404 if not found.</summary>
    public override async Task HandleAsync(GlossaryTermIdRequest req, CancellationToken ct)
    {
        var result = await _provider.Get(req.Id, ct).ConfigureAwait(false);

        if (!result.HasSucceeded(out var resultValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (resultValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(CatalogAnswerLog<GetGlossaryTermEndpointBase>.GetGlossaryTermGlossarytermNotFound(Logger.ForOwner<GetGlossaryTermEndpointBase>())), HttpContext)).ConfigureAwait(false);
            return;
        }

        var tree = await CategoryTrees.Load(_categories, GlossaryCategoryConfiguration.ImplementationName, Logger.ForOwner<GetGlossaryTermEndpointBase>(), ct).ConfigureAwait(false);
        if (!tree.HasSucceeded(out var treeValue) || treeValue is null)
        {
            await Send.ResultAsync(GlossaryCategoryLinks.Failure(tree.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var described = GlossaryCategoryLinks.Describe(resultValue, treeValue, Logger.ForOwner<GetGlossaryTermEndpointBase>());
        if (!described.HasSucceeded(out var describedValue) || describedValue is null)
        {
            await Send.ResultAsync(GlossaryCategoryLinks.Failure(described.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(describedValue, ct).ConfigureAwait(false);
    }
}

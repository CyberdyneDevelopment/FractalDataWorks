using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.DataSets.Abstractions;
using Fdw.MessageLogging;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Quality;
using Microsoft.AspNetCore.Http;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Catalog.Endpoints;

/// <summary>Endpoint that creates a new glossary term in the catalog.</summary>
public abstract class CreateGlossaryTermEndpointBase : Endpoint<GlossaryTermResponse, GlossaryTermResponse>
{
    private readonly IGlossaryTermConfigurationProvider _provider;
    private readonly ICategoryConfigurationProvider _categories;
    private readonly ITenantContext _tenant;

    /// <summary>Initializes a new instance of the <see cref="CreateGlossaryTermEndpointBase"/> class.</summary>
    /// <param name="provider">The configuration provider for quality and catalog data.</param>
    /// <param name="categories">Reads the Glossary category tree the terms are organised in.</param>
    /// <param name="tenant">The tenant the term is written in, which its category must be readable by (FDW-9615).</param>
    protected CreateGlossaryTermEndpointBase(IGlossaryTermConfigurationProvider provider, ICategoryConfigurationProvider categories, ITenantContext tenant)
    {
        _provider = provider;
        _categories = categories;
        _tenant = tenant;
    }

    /// <summary>Gets the authorization policy required for write operations.</summary>
    protected virtual string WritePolicy => "datastores:write";

    /// <summary>Configures the endpoint route, policies, and OpenAPI metadata.</summary>
    public override void Configure()
    {
        Post("/catalog/glossary");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(WritePolicy);
#endif
        Summary(s => s.Summary = "Create a glossary term");
    }

    /// <summary>Creates a new glossary term and returns the created resource with a 201 status.</summary>
    public override async Task HandleAsync(GlossaryTermResponse req, CancellationToken ct)
    {
        // The acronym facts and the name are judged before anything is written (FDW-1682).
        var checkedTerm = await AcronymFacts.Check(_provider, req.Name, req.StandsFor, req.IsApproved, null, Logger.ForOwner<CreateGlossaryTermEndpointBase>(), ct).ConfigureAwait(false);
        if (!checkedTerm.IsSuccess)
        {
            await Send.ResultAsync(GlossaryCategoryLinks.Failure(checkedTerm, HttpContext)).ConfigureAwait(false);
            return;
        }

        // The category the request names, before anything is written.
        var category = await GlossaryCategoryLinks.Requested(_categories, req.Category, Logger.ForOwner<CreateGlossaryTermEndpointBase>(), ct).ConfigureAwait(false);
        if (!category.HasSucceeded(out var categoryValue))
        {
            await Send.ResultAsync(GlossaryCategoryLinks.Failure(category.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        // Everyone who can read the term must be able to read its category, or they would be answered an unsound tree (FDW-9615).
        var scope = GlossaryCategoryLinks.Scoped(categoryValue.Tree, categoryValue.Id, _tenant, Logger.ForOwner<CreateGlossaryTermEndpointBase>());
        if (!scope.IsSuccess)
        {
            await Send.ResultAsync(GlossaryCategoryLinks.Failure(scope, HttpContext)).ConfigureAwait(false);
            return;
        }

        var config = GlossaryTermMapper.MapFromDto(req, categoryValue.Id);

        var result = await _provider.Create(config, "GlossaryTerm", "GlossaryTerm", config.Name, ct).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        req.Id = config.Id;
        var described = GlossaryCategoryLinks.Describe(config, categoryValue.Tree, Logger.ForOwner<CreateGlossaryTermEndpointBase>());
        if (!described.HasSucceeded(out var describedValue) || describedValue is null)
        {
            await Send.ResultAsync(GlossaryCategoryLinks.Failure(described.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        req.Category = describedValue.Category;
        req.CategoryPath = describedValue.CategoryPath;

        await Send.CreatedAtAsync<GetGlossaryTermEndpointBase>(new { Id = req.Id }, req, cancellation: ct).ConfigureAwait(false);
    }
}

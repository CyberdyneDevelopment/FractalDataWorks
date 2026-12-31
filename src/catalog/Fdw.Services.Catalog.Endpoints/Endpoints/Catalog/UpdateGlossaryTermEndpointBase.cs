using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.DataSets.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Quality;
using Fdw.Services.Quality.Configuration;
using Microsoft.AspNetCore.Http;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Catalog.Endpoints;

/// <summary>Endpoint that updates an existing glossary term in the catalog.</summary>
public abstract class UpdateGlossaryTermEndpointBase : Endpoint<UpdateGlossaryTermRequest, GlossaryTermResponse>
{
    private readonly IGlossaryTermConfigurationProvider _provider;
    private readonly ICategoryConfigurationProvider _categories;
    private readonly ITenantContext _tenant;

    /// <summary>Initializes a new instance of the <see cref="UpdateGlossaryTermEndpointBase"/> class.</summary>
    /// <param name="provider">The configuration provider for quality and catalog data.</param>
    /// <param name="categories">Reads the Glossary category tree the terms are organised in.</param>
    /// <param name="tenant">The tenant the writer acts in, which a category the request gives must be readable by (FDW-9615).</param>
    protected UpdateGlossaryTermEndpointBase(IGlossaryTermConfigurationProvider provider, ICategoryConfigurationProvider categories, ITenantContext tenant)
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
        Patch("/catalog/glossary/{Id}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(WritePolicy);
#endif
        Summary(s => s.Summary = "Update a glossary term");
    }

    /// <summary>Updates the glossary term identified by the request ID and returns the updated DTO.</summary>
    public override async Task HandleAsync(UpdateGlossaryTermRequest req, CancellationToken ct)
    {
        // Loading the existing row first and merging onto it (rather than building a fresh config
        // from the request alone) is what keeps a caller that only sends the fields it changed from
        // wiping everything else -- and is the only way Steward, Formula, RelatedTerms and
        // LinkedDataSets (none of which this update DTO exposes) survive an update at all; the prior
        // code did not read the existing row and hardcoded Steward to empty on every call.
        var existingResult = await _provider.Get(req.Id, ct).ConfigureAwait(false);
        if (!existingResult.HasSucceeded(out var existing))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(existingResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (existing is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(CatalogAnswerLog<UpdateGlossaryTermEndpointBase>.UpdateGlossaryTermGlossarytermNotFound(Logger.ForOwner<UpdateGlossaryTermEndpointBase>())), HttpContext)).ConfigureAwait(false);
            return;
        }

        // A category left out leaves the stored one; an empty name takes the term out of its category; a name must be a category of the
        // Glossary type.
        var category = await GlossaryCategoryLinks.Requested(_categories, req.Category, Logger.ForOwner<UpdateGlossaryTermEndpointBase>(), ct).ConfigureAwait(false);
        if (!category.HasSucceeded(out var categoryValue))
        {
            await Send.ResultAsync(GlossaryCategoryLinks.Failure(category.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        // The category the term will sit under must be in the tree before anything is written: a term that keeps a category that has gone
        // would otherwise be saved and then answered as a fault.
        var config = existing;
        var target = CategoryLinks.Label(
            categoryValue.Tree, GlossaryCategoryConfiguration.ImplementationName, req.Category is null ? config.CategoryId : categoryValue.Id, Logger.ForOwner<UpdateGlossaryTermEndpointBase>());
        if (!target.HasSucceeded(out _))
        {
            await Send.ResultAsync(GlossaryCategoryLinks.Failure(target.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        // Only a category the request gives is judged, as only a category given a new parent is: a term that keeps its category keeps it
        // (FDW-9615).
        if (req.Category is not null)
        {
            var scope = GlossaryCategoryLinks.Scoped(categoryValue.Tree, categoryValue.Id, _tenant, Logger.ForOwner<UpdateGlossaryTermEndpointBase>());
            if (!scope.IsSuccess)
            {
                await Send.ResultAsync(GlossaryCategoryLinks.Failure(scope, HttpContext)).ConfigureAwait(false);
                return;
            }
        }

        var merged = await CheckMerged(req, config, ct).ConfigureAwait(false);
        if (!merged.IsSuccess)
        {
            await Send.ResultAsync(GlossaryCategoryLinks.Failure(merged, HttpContext)).ConfigureAwait(false);
            return;
        }

        GlossaryTermMapper.ApplyDto(config, req, categoryValue.Id);

        var result = await _provider.Update(config, "GlossaryTerm", "GlossaryTerm", config.Name, ct).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        var described = GlossaryCategoryLinks.Describe(config, categoryValue.Tree, Logger.ForOwner<UpdateGlossaryTermEndpointBase>());
        if (!described.HasSucceeded(out var describedValue) || describedValue is null)
        {
            await Send.ResultAsync(GlossaryCategoryLinks.Failure(described.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(describedValue, ct).ConfigureAwait(false);
    }

    // The facts and the name the term will have once the request is merged onto it (FDW-1682): a field left out keeps what is stored.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result> CheckMerged(UpdateGlossaryTermRequest req, IGlossaryTermImplementationConfiguration config, CancellationToken ct) =>
        AcronymFacts.Check(
            _provider,
            req.Name is { } name ? name : config.Name,
            req.StandsFor is { } standsFor ? standsFor : config.StandsFor,
            req.IsApproved is { } approved ? approved : config.IsApproved,
            config.Id,
            Logger.ForOwner<UpdateGlossaryTermEndpointBase>(),
            ct);
}

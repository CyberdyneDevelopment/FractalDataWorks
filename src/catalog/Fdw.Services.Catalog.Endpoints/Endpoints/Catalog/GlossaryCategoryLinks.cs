using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Quality.Configuration;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Catalog.Endpoints;

/// <summary>
/// How a glossary term and the Glossary category tree meet (FDW-1466): a request names a category by its stable name, an answer carries
/// the name and the path, and a failure is answered as every endpoint answers one.
/// </summary>
internal static class GlossaryCategoryLinks
{
    /// <summary>Reads the Glossary tree and finds the category a request names, before anything is written.</summary>
    internal static Task<IGenericResult<(CategoryTree Tree, Guid? Id)>> Requested(
        ICategoryConfigurationProvider categories, string? name, ILogger logger, CancellationToken ct) =>
        CategoryLinks.Requested(categories, GlossaryCategoryConfiguration.ImplementationName, name, logger, ct);

    /// <summary>
    /// Checks, before the term is written, that everyone who can read it can read the category it is filed under (FDW-9615). A term is written in
    /// the tenant its writer acts in, with no organisation (the API sets none), so the category must be shared or the whole tenant's own; one of
    /// another tenant or of an organisation is refused with CategoryInvalid (400). A platform administrator who files a tenant's term under that
    /// tenant's own category acts in that tenant to do it.
    /// </summary>
    /// <param name="tree">The Glossary tree, as the writer reads it.</param>
    /// <param name="categoryId">The category the term is to sit under; null when it sits under none.</param>
    /// <param name="tenant">The tenant the writer acts in.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>Success, or the refusal that names the category.</returns>
    internal static IGenericResult Scoped(CategoryTree tree, Guid? categoryId, ITenantContext tenant, ILogger logger)
    {
        if (categoryId is null)
        {
            return GenericResult.Success();
        }

        return tenant.TenantId is { } tenantId
            ? CategoryLinks.Scoped(tree, GlossaryCategoryConfiguration.ImplementationName, categoryId, tenantId, null, logger)
            : GenericResult<bool>.Failure(
                DataSetsResultCodes.ByName("CategoryInvalid"), logger,
                ResultDetails.Create("reason", "a term is filed under a category in a tenant, and this request has none"));
    }

    /// <summary>Writes a term as the API answers it: its category by name and path.</summary>
    internal static IGenericResult<GlossaryTermResponse> Describe(
        IGlossaryTermImplementationConfiguration term, CategoryTree tree, ILogger logger)
    {
        var label = CategoryLinks.Label(tree, GlossaryCategoryConfiguration.ImplementationName, term.CategoryId, logger);
        if (label.IsFailure || label.Value is null)
        {
            return label.ToNewResult<GlossaryTermResponse>();
        }

        var response = GlossaryTermMapper.ToDto(term);
        response.Category = label.Value.Name;
        response.CategoryPath = label.Value.Path;
        return GenericResult<GlossaryTermResponse>.Success(response);
    }

    /// <summary>Writes a term, as the glossary terms domain table holds it, the way the API answers it: its category by name and path.</summary>
    internal static IGenericResult<GlossaryTermResponse> Describe(
        GlossaryTermDomainConfiguration term, CategoryTree tree, ILogger logger)
    {
        var label = CategoryLinks.Label(tree, GlossaryCategoryConfiguration.ImplementationName, term.CategoryId, logger);
        if (label.IsFailure || label.Value is null)
        {
            return label.ToNewResult<GlossaryTermResponse>();
        }

        var response = GlossaryTermMapper.ToDto(term);
        response.Category = label.Value.Name;
        response.CategoryPath = label.Value.Path;
        return GenericResult<GlossaryTermResponse>.Success(response);
    }

    /// <summary>The answer to a failed read or refused request.</summary>
    internal static IResult Failure(IGenericResult failure, HttpContext context) => ResultHttpStatusMapper.Answer(failure, context);
}

using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Quality.Configuration;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Catalog.Endpoints;

/// <summary>
/// Saves and deletes the version of a glossary term held at a place (FDW-2331). The place must be an organization or a workspace of the caller's tenant,
/// and the caller must hold the write right there; the tenant's version is the term itself, written by the term's own routes.
/// </summary>
internal static class GlossaryTermVersionWrite
{
    private const int MaxDefinition = 2000;
    private const int MaxFormula = 1000;
    private const int MaxName = 256;

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<SavedGlossaryTermVersionResponse>> Save<TOwner>(
        GlossaryTermVersionServices services, SaveGlossaryTermVersionRequest request, Guid callerTenantId, string writeRight, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        var term = await services.Terms.Get(request.Id, cancellationToken).ConfigureAwait(false);
        if (!term.HasSucceeded(out var termValue))
        {
            return term.PassUp<SavedGlossaryTermVersionResponse>();
        }

        if (termValue is not { } baseTerm)
        {
            return Failure.From(GlossaryTermVersionLog<TOwner>.TermNotFound(logger, request.Id.ToString("D")));
        }

        var invalid = Check(request, baseTerm.Name, logger);
        if (invalid is not null)
        {
            return Failure.From(invalid);
        }

        var allowed = await CallerPlaces.CanWrite(
            services.Ancestry, services.Authority, request.PlaceKind, request.PlaceId, callerTenantId, writeRight, logger, cancellationToken).ConfigureAwait(false);
        if (!allowed.IsSuccess)
        {
            return allowed.PassUp<SavedGlossaryTermVersionResponse>();
        }

        var name = NameOf(baseTerm.Name, request);
        var existing = await services.Versions.Get(name, cancellationToken).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue))
        {
            return existing.PassUp<SavedGlossaryTermVersionResponse>();
        }

        var version = Filled(existingValue, name, baseTerm, request);

        var saved = await services.Versions.Save(version, "GlossaryTermVersion", "GlossaryTermVersion", name, cancellationToken).ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            return saved.PassUp<SavedGlossaryTermVersionResponse>();
        }

        GlossaryTermVersionLog<TOwner>.Saved(logger, baseTerm.Name, PlaceText(request));
        return Result<SavedGlossaryTermVersionResponse>.Succeeded(new SavedGlossaryTermVersionResponse(request.PlaceKind, request.PlaceId, request.Definition, request.Formula, request.Owner, request.Steward));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> Delete<TOwner>(
        GlossaryTermVersionServices services, GlossaryTermVersionPlaceRequest request, Guid callerTenantId, string writeRight, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        var term = await services.Terms.Get(request.Id, cancellationToken).ConfigureAwait(false);
        if (!term.HasSucceeded(out var termValue))
        {
            return term.PassUp();
        }

        if (termValue is not { } baseTerm)
        {
            return Failure.From(GlossaryTermVersionLog<TOwner>.TermNotFound(logger, request.Id.ToString("D")));
        }

        var allowed = await CallerPlaces.CanWrite(
            services.Ancestry, services.Authority, request.PlaceKind, request.PlaceId, callerTenantId, writeRight, logger, cancellationToken).ConfigureAwait(false);
        if (!allowed.IsSuccess)
        {
            return allowed;
        }

        var name = NameOf(baseTerm.Name, request);
        var existing = await services.Versions.Get(name, cancellationToken).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue))
        {
            return existing.PassUp();
        }

        if (existingValue is null)
        {
            return Failure.From(GlossaryTermVersionLog<TOwner>.VersionNotFound(logger, baseTerm.Name, PlaceText(request)));
        }

        var deleted = await services.Versions.Delete(name, cancellationToken).ConfigureAwait(false);
        if (deleted.IsSuccess)
        {
            GlossaryTermVersionLog<TOwner>.Deleted(logger, baseTerm.Name, PlaceText(request));
        }

        return deleted;
    }

    // The version to write: the one held at the place with the request's text on it, or a new one for the place when none is held.
    private static IGlossaryTermVersionImplementationConfiguration Filled(
        IGlossaryTermVersionImplementationConfiguration? existing,
        string name,
        IGlossaryTermImplementationConfiguration baseTerm,
        SaveGlossaryTermVersionRequest request)
    {
        IGlossaryTermVersionImplementationConfiguration version;
        if (existing is null)
        {
            version = new GlossaryTermVersionImplementationConfiguration
            {
                Name = name,
                BaseTermId = baseTerm.Id,
                TermName = baseTerm.Name,
                ScopeKind = request.PlaceKind,
                ScopeId = request.PlaceId,
            };
        }
        else
        {
            version = existing;
        }

        version.Definition = request.Definition;
        version.Formula = request.Formula;
        version.Owner = request.Owner;
        version.Steward = request.Steward;
        return version;
    }

    // The stored name: the term's name joined to the place, so it is unique per place and a name still finds exactly one row.
    private static string NameOf(string termName, GlossaryTermVersionPlaceRequest place)
        => string.Create(CultureInfo.InvariantCulture, $"{termName}@{place.PlaceKind}:{place.PlaceId:D}");

    private static string PlaceText(GlossaryTermVersionPlaceRequest place)
        => string.Create(CultureInfo.InvariantCulture, $"{place.PlaceKind} '{place.PlaceId:D}'");

    [ReturnsResultCodeRange(22742, 22747)]
    private static IGenericMessage? Check<TOwner>(SaveGlossaryTermVersionRequest request, string term, ILogger<TOwner> logger)
    {
        if (string.IsNullOrWhiteSpace(request.Definition))
        {
            return GlossaryTermVersionLog<TOwner>.DefinitionEmpty(logger, term);
        }

        if (request.Definition.Length > MaxDefinition)
        {
            return GlossaryTermVersionLog<TOwner>.DefinitionTooLong(logger, term, request.Definition.Length, MaxDefinition);
        }

        if (string.IsNullOrWhiteSpace(request.Owner))
        {
            return GlossaryTermVersionLog<TOwner>.OwnerEmpty(logger, term);
        }

        if (request.Owner.Length > MaxName)
        {
            return GlossaryTermVersionLog<TOwner>.OwnerTooLong(logger, term, request.Owner.Length, MaxName);
        }

        if (request.Formula is { Length: > MaxFormula })
        {
            return GlossaryTermVersionLog<TOwner>.FormulaTooLong(logger, term, request.Formula.Length, MaxFormula);
        }

        return request.Steward is { Length: > MaxName }
            ? GlossaryTermVersionLog<TOwner>.StewardTooLong(logger, term, request.Steward.Length, MaxName)
            : null;
    }
}

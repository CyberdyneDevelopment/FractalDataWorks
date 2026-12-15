using System;
using System.Globalization;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Settings;
using Fdw.Web.RestEndpoints.Logging;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.RestEndpoints.Pagination;

/// <summary>
/// Reads <c>?skip=</c> and <c>?take=</c> from a list request and resolves the page size from settings.
/// </summary>
/// <remarks>
/// Why one reader for every list endpoint: the parsing lived privately in one CRUD base, so every
/// other list endpoint answered in the paged envelope while returning the whole table with
/// <c>skip 0, take = count</c>. The envelope promised paging nothing applied. One reader means a
/// list endpoint pages by calling it rather than by re-implementing it.
/// <para>
/// Why the page sizes come from settings and nothing else: they were the constants 100 and 1000,
/// used whenever <see cref="SettingDefinitions.MaxPaginationSize"/> was absent, and no list endpoint
/// ever passed a settings provider, so the setting was never read and nothing could change either
/// number. Both sizes are now <see cref="SettingDefinitions.DefaultPaginationSize"/> and
/// <see cref="SettingDefinitions.MaxPaginationSize"/>, resolved for the caller's tenant and role, and a
/// list request fails when either is missing.
/// </para>
/// <para>
/// Why the settings provider is read from the request's services: every list endpoint calls this
/// reader with its <see cref="HttpContext"/>, so resolving the provider here reaches all of them at
/// once. Passed in by each endpoint instead, it was an optional argument none of them supplied.
/// </para>
/// <para>
/// Why a caller an API key authenticated is sized from other settings (FDW-1209): a key is a service running unattended,
/// and a page cut short is wrong data to it, where the limits exist to protect an interactive caller.
/// <see cref="SettingDefinitions.ApiKeyDefaultPaginationSize"/> and <see cref="SettingDefinitions.ApiKeyMaxPaginationSize"/>
/// are resolved like the two above, and 0 means no limit. A key is told apart by the scheme that authenticated it
/// (<see cref="ApiKeyAuthenticationSchemes.Authenticated"/>), not by a role, which a person signed in holds too.
/// </para>
/// </remarks>
public static class PaginationQuery
{
    /// <summary>
    /// The 1.8.0 synchronous form of <c>Parse</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<PaginatedListRequest> Parse(HttpContext context, ILogger logger)
        => Parse(context, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>
    /// Reads the page a list request asks for and resolves its size from settings.
    /// </summary>
    /// <param name="context">The current request.</param>
    /// <param name="logger">The calling endpoint's logger.</param>
    /// <param name="cancellationToken">Cancels the read of the paging settings.</param>
    /// <returns>
    /// The page to cut; a failure when <c>skip</c> or <c>take</c> is not a valid number, or when a
    /// paging setting is missing.
    /// </returns>
    public static async Task<IGenericResult<PaginatedListRequest>> Parse(HttpContext context, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (ReadNumber(context.Request.Query, "skip", 0, logger, out var skip) is { } skipInvalid)
            return GenericResult<PaginatedListRequest>.Failure(skipInvalid);

        if (ReadNumber(context.Request.Query, "take", 1, logger, out var take) is { } takeInvalid)
            return GenericResult<PaginatedListRequest>.Failure(takeInvalid);

        return await Resolve(context, logger, skip.GetValueOrDefault(), take, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The 1.8.0 synchronous form of <c>Resolve</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<PaginatedListRequest> Resolve(HttpContext context, ILogger logger, int skip, int? requestedTake)
        => Resolve(context, logger, skip, requestedTake, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>
    /// Resolves the page for a skip and an optional requested take, sizing it from settings.
    /// </summary>
    /// <param name="context">The current request; its services supply the settings provider and its user the tenant and role.</param>
    /// <param name="logger">The calling endpoint's logger.</param>
    /// <param name="skip">How many items to skip; already validated as zero or more.</param>
    /// <param name="requestedTake">The take the caller asked for, or <see langword="null"/> when it asked for none.</param>
    /// <param name="cancellationToken">Cancels the read of the paging settings.</param>
    /// <returns>The page to cut, its take capped at <see cref="SettingDefinitions.MaxPaginationSize"/>; a failure when a paging setting is missing.</returns>
    /// <remarks>
    /// For endpoints whose request declares its own paging fields, so their page sizes come from the
    /// same settings as every other list.
    /// </remarks>
    public static async Task<IGenericResult<PaginatedListRequest>> Resolve(
        HttpContext context, ILogger logger, int skip, int? requestedTake, CancellationToken cancellationToken = default)
    {
        if (context.RequestServices.GetService<IEffectiveSettingsProvider>() is not { } settings)
            return GenericResult<PaginatedListRequest>.Failure(
                EndpointLogger.PaginationSettingsUnavailable(logger, nameof(IEffectiveSettingsProvider)));

        var (tenantId, roleName) = Caller(context);

        return ApiKeyAuthenticationSchemes.Authenticated(context.User)
            ? await ResolveForApiKey(settings, logger, skip, requestedTake, tenantId, roleName, cancellationToken).ConfigureAwait(false)
            : await ResolveForUser(settings, logger, skip, requestedTake, tenantId, roleName, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The 1.8.0 synchronous form of <c>ResolveBatchSize</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<int> ResolveBatchSize(HttpContext context, ILogger logger)
        => ResolveBatchSize(context, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>
    /// Resolves the size of the batches a read of every row is cut into, which is not a limit on what the caller gets.
    /// </summary>
    /// <param name="context">The current request.</param>
    /// <param name="logger">The calling endpoint's logger.</param>
    /// <param name="cancellationToken">Cancels the read of the paging settings.</param>
    /// <returns>The batch size: the default page the interactive settings give the caller's tenant and role, cut at their largest page; a failure when either setting is missing.</returns>
    /// <remarks>
    /// For an endpoint that reads page after page to answer a <see cref="PaginatedListRequest.IsUnlimited"/> request, or to
    /// stream an export. Always the interactive pair, whoever asks: the batch is how much is held in memory at once, which is
    /// not what an API key's limit settings decide, and there is one number to tune and one way for it to be missing.
    /// </remarks>
    public static async Task<IGenericResult<int>> ResolveBatchSize(HttpContext context, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (context.RequestServices.GetService<IEffectiveSettingsProvider>() is not { } settings)
            return GenericResult<int>.Failure(
                EndpointLogger.PaginationSettingsUnavailable(logger, nameof(IEffectiveSettingsProvider)));

        var (tenantId, roleName) = Caller(context);
        var batch = await ResolveForUser(settings, logger, 0, null, tenantId, roleName, cancellationToken).ConfigureAwait(false);
        return batch.IsFailure
            ? batch.ToNewResult<int>()
            : GenericResult<int>.Success(batch.Value!.Take);
    }

    // A caller an API key authenticated: no limit unless the ApiKey settings set one. 0 is how an operator says so, and a
    // setting that is absent, unreadable or negative is refused, never read as 0.
    private static async Task<IGenericResult<PaginatedListRequest>> ResolveForApiKey(
        IEffectiveSettingsProvider settings, ILogger logger, int skip, int? requestedTake, Guid? tenantId, string? roleName, CancellationToken cancellationToken)
    {
        var maxTake = await ApiKeyLimit(settings, logger, SettingDefinitions.ApiKeyMaxPaginationSize, tenantId, roleName, cancellationToken).ConfigureAwait(false);
        if (maxTake.IsFailure)
            return maxTake.ToNewResult<PaginatedListRequest>();

        var defaultTake = await ApiKeyLimit(settings, logger, SettingDefinitions.ApiKeyDefaultPaginationSize, tenantId, roleName, cancellationToken).ConfigureAwait(false);
        if (defaultTake.IsFailure)
            return defaultTake.ToNewResult<PaginatedListRequest>();

        EndpointLogger.ApiKeyPaginationLimits(logger, defaultTake.Value, maxTake.Value);

        if (requestedTake is null && defaultTake.Value == 0 && maxTake.Value == 0)
        {
            EndpointLogger.ApiKeyPaginationUnlimited(logger, skip);
            return GenericResult<PaginatedListRequest>.Success(
                new PaginatedListRequest { Skip = skip, Take = PaginatedListRequest.NoLimitTake, IsUnlimited = true });
        }

        var wanted = requestedTake is { } asked ? asked : WithoutAsking(defaultTake.Value);
        if (maxTake.Value > 0 && wanted > maxTake.Value)
        {
            EndpointLogger.PaginationTakeCapped(logger, wanted, maxTake.Value);
            wanted = maxTake.Value;
        }

        return GenericResult<PaginatedListRequest>.Success(new PaginatedListRequest { Skip = skip, Take = wanted });
    }

    // The take of a request that named none: the default page, or every row when the default is 0 (a largest page, if one is
    // set, still cuts it).
    private static int WithoutAsking(int defaultTake)
        => defaultTake == 0 ? PaginatedListRequest.NoLimitTake : defaultTake;

    private static async Task<IGenericResult<int>> ApiKeyLimit(
        IEffectiveSettingsProvider settings, ILogger logger, string settingName, Guid? tenantId, string? roleName, CancellationToken cancellationToken)
    {
        var read = await settings.Read<int>(settingName, tenantId, roleName, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } stated)
            return read.ToNewResult<int>();

        return stated.TryGetValue(out var limit) && limit >= 0
            ? GenericResult<int>.Success(limit)
            : GenericResult<int>.Failure(EndpointLogger.ApiKeyPaginationSettingInvalid(logger, settingName));
    }

    // A setting that must be a positive number for the caller's scope: one that cannot be read answers the read's own failure (FDW-8119), one nobody states or
    // that is not positive answers the missing-setting refusal that names it.
    private static async Task<IGenericResult<int>> Positive(
        IEffectiveSettingsProvider settings, ILogger logger, string settingName, Guid? tenantId, string? roleName, CancellationToken cancellationToken)
    {
        var read = await settings.Read<int>(settingName, tenantId, roleName, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } stated)
            return read.ToNewResult<int>();

        return stated.TryGetValue(out var value) && value > 0
            ? GenericResult<int>.Success(value)
            : GenericResult<int>.Failure(EndpointLogger.PaginationSettingMissing(logger, settingName));
    }

    private static async Task<IGenericResult<PaginatedListRequest>> ResolveForUser(
        IEffectiveSettingsProvider settings, ILogger logger, int skip, int? requestedTake, Guid? tenantId, string? roleName, CancellationToken cancellationToken)
    {
        // Both are resolved on every request, not only when needed, so a missing setting fails the
        // first list call rather than only the ones that happen to omit ?take=.
        var maxTake = await Positive(settings, logger, SettingDefinitions.MaxPaginationSize, tenantId, roleName, cancellationToken).ConfigureAwait(false);
        if (maxTake.IsFailure)
            return maxTake.ToNewResult<PaginatedListRequest>();

        var defaultTake = await Positive(settings, logger, SettingDefinitions.DefaultPaginationSize, tenantId, roleName, cancellationToken).ConfigureAwait(false);
        if (defaultTake.IsFailure)
            return defaultTake.ToNewResult<PaginatedListRequest>();

        var take = requestedTake is { } asked ? asked : defaultTake.Value;
        if (take > maxTake.Value)
        {
            EndpointLogger.PaginationTakeCapped(logger, take, maxTake.Value);
            take = maxTake.Value;
        }

        return GenericResult<PaginatedListRequest>.Success(new PaginatedListRequest { Skip = skip, Take = take });
    }

    /// <summary>
    /// The 1.8.0 synchronous form of <c>ResolveCalculatedRowCap</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<int> ResolveCalculatedRowCap(HttpContext context, ILogger logger)
        => ResolveCalculatedRowCap(context, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>
    /// Resolves the most rows a data query may read to filter or sort on a calculated field (FDW-1045), which the caller's
    /// role, tenant or the server can set.
    /// </summary>
    /// <param name="context">The HTTP context of the request.</param>
    /// <param name="logger">The logger a failure is written to.</param>
    /// <param name="cancellationToken">Cancels the read of the setting.</param>
    /// <returns>The cap, or the failure when the setting provider is absent or the setting resolves to nothing positive.</returns>
    /// <remarks>
    /// Resolved on every data query, like the pagination limits, so a missing setting fails the first query and not only
    /// the ones that happen to name a calculated field.
    /// </remarks>
    public static async Task<IGenericResult<int>> ResolveCalculatedRowCap(HttpContext context, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (context.RequestServices.GetService<IEffectiveSettingsProvider>() is not { } settings)
            return GenericResult<int>.Failure(
                EndpointLogger.PaginationSettingsUnavailable(logger, nameof(IEffectiveSettingsProvider)));

        var (tenantId, roleName) = Caller(context);
        return await Positive(settings, logger, SettingDefinitions.MaxCalculatedFilterRows, tenantId, roleName, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The 1.8.0 synchronous form of <c>ResolvePage</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<PaginatedListRequest> ResolvePage(HttpContext context, ILogger logger, int page, int? requestedPageSize)
        => ResolvePage(context, logger, page, requestedPageSize, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>
    /// Resolves a page for endpoints whose request pages by number (<c>Page</c>/<c>PageSize</c>) rather
    /// than by skip and take, sizing it from the same settings as every other list.
    /// </summary>
    /// <param name="context">The current request.</param>
    /// <param name="logger">The calling endpoint's logger.</param>
    /// <param name="page">The 1-based page number the caller asked for.</param>
    /// <param name="requestedPageSize">The page size the caller asked for, or <see langword="null"/> when it asked for none.</param>
    /// <param name="cancellationToken">Cancels the read of the paging settings.</param>
    /// <returns>
    /// The page to cut, with <see cref="PaginatedListRequest.Skip"/> set to the items before it; a failure
    /// when the page or page size is not a positive number, or when a paging setting is missing.
    /// </returns>
    /// <remarks>
    /// Why a page below 1 or a page size below 1 is refused rather than corrected: those requests
    /// used to be quietly clamped to page 1 of 25, so a caller's mistake came back as a different
    /// page than it asked for with nothing to say so.
    /// </remarks>
    public static async Task<IGenericResult<PaginatedListRequest>> ResolvePage(
        HttpContext context, ILogger logger, int page, int? requestedPageSize, CancellationToken cancellationToken = default)
    {
        if (page < 1)
            return GenericResult<PaginatedListRequest>.Failure(EndpointLogger.PaginationValueInvalid(
                logger, "page", page.ToString(CultureInfo.InvariantCulture), "a whole number of 1 or more"));

        if (requestedPageSize < 1)
            return GenericResult<PaginatedListRequest>.Failure(EndpointLogger.PaginationValueInvalid(
                logger, "pageSize", requestedPageSize.Value.ToString(CultureInfo.InvariantCulture), "a whole number of 1 or more"));

        var sized = await Resolve(context, logger, 0, requestedPageSize, cancellationToken).ConfigureAwait(false);
        if (sized.IsFailure)
            return sized;

        // Why page 1 only: with no page size to multiply by, the whole list is the one page, and a later page would be a
        // multiple of the largest take -- an offset past every row, answered as an empty page the caller reads as the end.
        if (sized.Value!.IsUnlimited)
            return page == 1
                ? sized
                : GenericResult<PaginatedListRequest>.Failure(EndpointLogger.PaginationValueInvalid(
                    logger, "page", page.ToString(CultureInfo.InvariantCulture),
                    "1, because no page size applies to this caller and the whole list is one page"));

        return GenericResult<PaginatedListRequest>.Success(new PaginatedListRequest
        {
            Skip = (page - 1) * sized.Value!.Take,
            Take = sized.Value.Take,
        });
    }

    /// <summary>
    /// Reads one paging query parameter.
    /// </summary>
    /// <returns><see langword="null"/> when the parameter is absent or valid; otherwise the message refusing it.</returns>
    private static IGenericMessage? ReadNumber(IQueryCollection query, string name, int minimum, ILogger logger, out int? value)
    {
        value = null;
        if (!query.TryGetValue(name, out var raw))
            return null;

        if (int.TryParse(raw.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            && parsed >= minimum)
        {
            value = parsed;
            return null;
        }

        return EndpointLogger.PaginationValueInvalid(
            logger, name, raw.ToString(),
            string.Create(CultureInfo.InvariantCulture, $"a whole number of {minimum} or more"));
    }

    private static (Guid? TenantId, string? RoleName) Caller(HttpContext context)
    {
        Guid? tenantId = null;
        var tenantClaim = context.User.FindFirst(ClaimDefinitions.tenantId.Name)?.Value;
        if (!string.IsNullOrEmpty(tenantClaim) && Guid.TryParse(tenantClaim, out var parsedTenantId))
            tenantId = parsedTenantId;

        var roleClaim = context.User.FindFirst(ClaimTypes.Role)?.Value;
        return (tenantId, string.IsNullOrEmpty(roleClaim) ? null : roleClaim);
    }
}

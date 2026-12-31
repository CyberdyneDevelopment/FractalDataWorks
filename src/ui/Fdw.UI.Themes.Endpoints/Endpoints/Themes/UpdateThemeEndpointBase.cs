using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.UI.Themes.Endpoints;

/// <summary>
/// Base endpoint to update an existing UI theme configuration.
/// Subclasses must implement lookup and update logic.
/// </summary>
/// <typeparam name="TRequest">The update theme request type.</typeparam>
/// <typeparam name="TDetail">The theme detail DTO type.</typeparam>
public abstract class UpdateThemeEndpointBase<TRequest, TDetail> : Endpoint<TRequest, TDetail>
    where TRequest : notnull, new()
    where TDetail : class
{
    /// <summary>Initializes a new instance of the <see cref="UpdateThemeEndpointBase{TRequest, TDetail}"/> class.</summary>
    protected UpdateThemeEndpointBase(ILogger<UpdateThemeEndpointBase<TRequest, TDetail>> logger)
    {
        Logger = logger;
    }

    /// <summary>Gets the resource name used for routing and policies.</summary>
    protected virtual string ResourceName => "themes";

    /// <summary>Gets the authorization policy name for write operations.</summary>
    protected virtual string WritePolicy => "configurations:write";

    /// <summary>Gets the logger instance. Resolved during HandleAsync.</summary>
    protected new ILogger<UpdateThemeEndpointBase<TRequest, TDetail>> Logger { get; }

    /// <summary>Configures the endpoint route, policies, and OpenAPI metadata.</summary>
    public override void Configure()
    {
        Patch($"/{ResourceName}/{{Name}}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(WritePolicy);
#endif
        Summary(s =>
        {
            s.Summary = $"Update a {ResourceName}";
            s.Description = $"Updates an existing UI {ResourceName} configuration.";
        });
    }

    /// <summary>
    /// Updates the theme identified by name. Every failure, a refusal of the provider included, is answered through
    /// <see cref="ResultHttpStatusMapper"/> with its own code and status (FDW-8232: a refused default theme write answered 500).
    /// </summary>
    public override async Task HandleAsync(TRequest req, CancellationToken ct)
    {
        var existing = await FindTheme(GetThemeName(req), ct).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(existing, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (existingValue is not { } found)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UIThemesAnswerLog<UpdateThemeEndpointBase<TRequest, TDetail>>.UpdateThemeNotFound(Logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var updated = await ApplyUpdate(req, found, ct).ConfigureAwait(false);
        if (!updated.HasSucceeded(out var updatedValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(updated, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (updatedValue is not { } answer)
        {
            // A success with no value is answered with the named failure that says so, never as a success the mapper cannot read.
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(updated.NoValueReason()), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(answer, ct).ConfigureAwait(false);
    }

    /// <summary>Extracts the theme name from the request. Override to provide the name.</summary>
    protected virtual string GetThemeName(TRequest req) => string.Empty;

    /// <summary>Finds a theme by name.</summary>
    /// <param name="name">The theme's name.</param>
    /// <param name="ct">The request's cancellation token.</param>
    /// <returns>The theme; a success holding no value when no theme the caller can read has the name; a failure the route answers with its code.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result<TDetail?>> FindTheme(string name, CancellationToken ct);

    /// <summary>Applies the update request to the existing theme and saves it.</summary>
    /// <param name="req">The update request.</param>
    /// <param name="existing">The theme <see cref="FindTheme"/> found.</param>
    /// <param name="ct">The request's cancellation token.</param>
    /// <returns>The updated theme, or the failure the route answers with its code (a refusal of the provider's write gate among them).</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result<TDetail>> ApplyUpdate(TRequest req, TDetail existing, CancellationToken ct);
}

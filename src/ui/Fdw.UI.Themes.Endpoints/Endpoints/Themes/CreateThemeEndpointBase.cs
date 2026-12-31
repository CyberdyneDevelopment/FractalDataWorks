using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.UI.Themes.Endpoints;

/// <summary>
/// Base endpoint to create a new UI theme configuration.
/// Validates uniqueness by name before creating.
/// </summary>
/// <typeparam name="TRequest">The create theme request type.</typeparam>
/// <typeparam name="TDetail">The theme detail DTO type.</typeparam>
public abstract class CreateThemeEndpointBase<TRequest, TDetail> : Endpoint<TRequest, TDetail>
    where TRequest : notnull, new()
    where TDetail : class
{
    /// <summary>Initializes a new instance of the <see cref="CreateThemeEndpointBase{TRequest, TDetail}"/> class.</summary>
    protected CreateThemeEndpointBase(ILogger<CreateThemeEndpointBase<TRequest, TDetail>> logger)
    {
        Logger = logger;
    }

    /// <summary>Gets the resource name used for routing and policies.</summary>
    protected virtual string ResourceName => "themes";

    /// <summary>Gets the authorization policy name for write operations.</summary>
    protected virtual string WritePolicy => "configurations:write";

    /// <summary>Gets the logger instance. Resolved during HandleAsync.</summary>
    protected new ILogger<CreateThemeEndpointBase<TRequest, TDetail>> Logger { get; }

    /// <summary>Configures the endpoint route, policies, and OpenAPI metadata.</summary>
    public override void Configure()
    {
        Post($"/{ResourceName}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(WritePolicy);
#endif
        Summary(s =>
        {
            s.Summary = $"Create a new {ResourceName}";
            s.Description = $"Creates a new UI {ResourceName} configuration.";
        });
    }

    /// <summary>
    /// Creates a new theme after verifying that no theme with the same name exists. Every failure, a taken name and a refusal of the provider included,
    /// is answered through <see cref="ResultHttpStatusMapper"/> with its own code and status (FDW-8232).
    /// </summary>
    public override async Task HandleAsync(TRequest req, CancellationToken ct)
    {
        var name = GetThemeName(req);

        var exists = await ThemeExists(name, ct).ConfigureAwait(false);
        if (!exists.HasSucceeded(out var existsValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(exists, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (existsValue)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UIThemesAnswerLog<CreateThemeEndpointBase<TRequest, TDetail>>.ThemeNameTaken(Logger, name)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var created = await CreateTheme(req, ct).ConfigureAwait(false);
        if (!created.HasSucceeded(out var createdValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(created, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (createdValue is not { } theme)
        {
            // A success with no value is answered with the named failure that says so, never as a success the mapper cannot read.
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(created.NoValueReason()), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.ResponseAsync(theme, 201, ct).ConfigureAwait(false);
    }

    /// <summary>Extracts the theme name from the request. Override to provide the name.</summary>
    protected virtual string GetThemeName(TRequest req) => string.Empty;

    /// <summary>Says whether a theme with the given name already exists.</summary>
    /// <param name="name">The name the request asks for.</param>
    /// <param name="ct">The request's cancellation token.</param>
    /// <returns>Whether the name is taken, or the failure the route answers with its code.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result<bool>> ThemeExists(string name, CancellationToken ct);

    /// <summary>Creates a new theme from the request and saves it.</summary>
    /// <param name="req">The create request.</param>
    /// <param name="ct">The request's cancellation token.</param>
    /// <returns>The created theme, or the failure the route answers with its code.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result<TDetail>> CreateTheme(TRequest req, CancellationToken ct);
}

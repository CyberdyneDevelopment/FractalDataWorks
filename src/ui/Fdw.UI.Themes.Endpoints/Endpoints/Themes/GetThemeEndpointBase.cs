using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.UI.Themes.Endpoints;

/// <summary>
/// Base endpoint to retrieve a theme by name.
/// Subclasses must implement <see cref="FindTheme"/> to provide the theme data.
/// </summary>
/// <typeparam name="TDetail">The theme detail DTO type.</typeparam>
public abstract class GetThemeEndpointBase<TDetail> : Endpoint<ThemeNameRequest, TDetail>
    where TDetail : class
{
    /// <summary>Initializes a new instance of the <see cref="GetThemeEndpointBase{TDetail}"/> class.</summary>
    protected GetThemeEndpointBase(ILogger<GetThemeEndpointBase<TDetail>> logger)
    {
        Logger = logger;
    }

    /// <summary>Gets the resource name used for routing and policies.</summary>
    protected virtual string ResourceName => "themes";

    /// <summary>Gets the authorization policy name for read operations.</summary>
    protected virtual string ReadPolicy => "configurations:read";

    /// <summary>Gets the logger instance. Resolved during HandleAsync.</summary>
    protected new ILogger<GetThemeEndpointBase<TDetail>> Logger { get; }

    /// <summary>Configures the endpoint route, policies, and OpenAPI metadata.</summary>
    public override void Configure()
    {
        Get($"/{ResourceName}/{{Name}}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ReadPolicy);
#endif
        Summary(s =>
        {
            s.Summary = $"Get {ResourceName} by name";
            s.Description = $"Returns the full configuration for a specific {ResourceName}.";
        });
    }

    /// <summary>
    /// Retrieves a theme by name. A name no theme holds and every failure are answered through <see cref="ResultHttpStatusMapper"/> with their own code
    /// and status (FDW-8232), not a hand-built body.
    /// </summary>
    public override async Task HandleAsync(ThemeNameRequest req, CancellationToken ct)
    {
        var theme = await FindTheme(req.Name, ct).ConfigureAwait(false);
        if (!theme.HasSucceeded(out var themeValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(theme, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (themeValue is not { } found)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UIThemesAnswerLog<GetThemeEndpointBase<TDetail>>.ThemeNotFound(Logger, req.Name)), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(found, ct).ConfigureAwait(false);
    }

    /// <summary>Finds a theme by name.</summary>
    /// <param name="name">The theme's name.</param>
    /// <param name="ct">The request's cancellation token.</param>
    /// <returns>The theme; a success holding no value when no theme the caller can read has the name; a failure the route answers with its code.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result<TDetail?>> FindTheme(string name, CancellationToken ct);
}

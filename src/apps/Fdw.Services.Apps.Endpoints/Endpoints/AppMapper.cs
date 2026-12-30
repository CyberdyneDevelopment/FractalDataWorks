using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Apps.Configuration;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Maps between an app as it is kept and an app as the API states it.</summary>
internal static class AppMapper
{
    /// <summary>Maps a stored app to the response.</summary>
    /// <param name="app">The app, read with its services.</param>
    /// <returns>The response, its services in the app's order.</returns>
    public static AppResponse ToResponse(IAppImplementationConfiguration app) => new()
    {
        Id = app.Id,
        Name = app.Name,
        Slug = app.Slug,
        DisplayName = app.DisplayName,
        AppType = app.Implementation,
        Services = [.. app.Services.OrderBy(service => service.Ordinal).Select(service => service.ServiceName)],
    };

    /// <summary>Maps the services a request states to the rows an app keeps: a service's place in the request is its place in the app.</summary>
    /// <param name="services">The services' names, in order.</param>
    /// <returns>The rows.</returns>
    public static IList<AppServiceConfiguration> ToServices(IReadOnlyList<string> services)
        => [.. services.Select((name, place) => new AppServiceConfiguration { ServiceName = name, Ordinal = place })];
}

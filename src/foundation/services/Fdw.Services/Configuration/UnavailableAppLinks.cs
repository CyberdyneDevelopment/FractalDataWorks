using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Configuration;

/// <summary>The app links of a host that has no apps: every member is in no app, and putting one in an app is refused (FDW-10000).</summary>
/// <remarks>
/// A host without the apps package starts, reads, saves and deletes as before. A link another host wrote, on a store the two share, stays when this host deletes the member; it
/// has no effect, because only members that are there are listed.
/// </remarks>
public sealed class UnavailableAppLinks : IConfigurationAppLinks
{
    private readonly ILogger<UnavailableAppLinks> _logger;

    /// <summary>Initializes a new instance of the <see cref="UnavailableAppLinks"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public UnavailableAppLinks(ILogger<UnavailableAppLinks>? logger = null)
    {
        _logger = logger ?? NullLogger<UnavailableAppLinks>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21713)]
    public Task<Result> Attach(AppLinkRequest request, string app, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Failure.From(DefaultConfigurationProviderLog<UnavailableAppLinks>.AppLinksUnavailable(_logger, app)));

    /// <inheritdoc />
    [ReturnsResultCodes(21713)]
    public Task<Result> Detach(AppLinkRequest request, string app, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Failure.From(DefaultConfigurationProviderLog<UnavailableAppLinks>.AppLinksUnavailable(_logger, app)));

    /// <inheritdoc />
    [ReturnsResultCodes]
    public Task<Result<IReadOnlyList<AppLink>>> AppsOf(AppLinkRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult(Result<IReadOnlyList<AppLink>>.Succeeded([]));

    /// <inheritdoc />
    [ReturnsResultCodes(21713)]
    public Task<Result<IReadOnlyList<Guid>>> MembersOf(string kind, string app, CancellationToken cancellationToken = default)
        => Task.FromResult<Result<IReadOnlyList<Guid>>>(Failure.From(DefaultConfigurationProviderLog<UnavailableAppLinks>.AppLinksUnavailable(_logger, app)));

    /// <inheritdoc />
    [ReturnsResultCodes(21713)]
    public Task<Result<IFilterNode>> InApp(string kind, string app, CancellationToken cancellationToken = default)
        => Task.FromResult<Result<IFilterNode>>(Failure.From(DefaultConfigurationProviderLog<UnavailableAppLinks>.AppLinksUnavailable(_logger, app)));

    /// <inheritdoc />
    [ReturnsResultCodes]
    public Task<Result> Release(AppLinkRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        DefaultConfigurationProviderLog<UnavailableAppLinks>.AppLinksNotKept(_logger, request.Kind, request.Name);
        return Task.FromResult(Result.Succeeded());
    }
}

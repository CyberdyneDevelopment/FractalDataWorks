using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Configuration;

/// <summary>The members that are in one app (FDW-10411). A member made through the scope is put in the app.</summary>
public sealed class AppScope : ConfigurationScopeBase
{
    private readonly string _app;
    private readonly ILogger<AppScope> _logger;

    /// <summary>Initializes a new instance of the <see cref="AppScope"/> class.</summary>
    /// <param name="app">The app's name or slug.</param>
    /// <param name="platformMembers">Whether reads also answer platform-wide members.</param>
    /// <param name="logger">The logger.</param>
    public AppScope(string app, PlatformMembers platformMembers, ILogger<AppScope>? logger)
        : base($"app '{app}'", platformMembers)
    {
        _app = app;
        _logger = logger ?? NullLogger<AppScope>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IFilterNode>> Members<TImplementationConfiguration>(
        IDomainConfigurationProvider<TImplementationConfiguration> domain, CancellationToken cancellationToken = default)
        => domain is IAppLinkedConfigurationProvider<TImplementationConfiguration> linked
            ? await linked.AppLinks.InApp(linked.AppLinkKind, _app, cancellationToken).ConfigureAwait(false)
            : Failure.From(ConfigurationScopeLog<AppScope>.DomainNotScoped(_logger, typeof(TImplementationConfiguration).Name, Name));

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Put<TImplementationConfiguration>(
        IDomainConfigurationProvider<TImplementationConfiguration> domain, TImplementationConfiguration record, ConfigurationWriteScope unit,
        CancellationToken cancellationToken = default)
        => domain is IAppLinkedConfigurationProvider<TImplementationConfiguration> linked
            ? await linked.AppLinks.Attach(new AppLinkRequest(linked.AppLinkKind, record.Id, record.Name), _app, unit, cancellationToken).ConfigureAwait(false)
            : Failure.From(ConfigurationScopeLog<AppScope>.DomainNotScoped(_logger, typeof(TImplementationConfiguration).Name, Name));
}

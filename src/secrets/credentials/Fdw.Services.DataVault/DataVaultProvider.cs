using Fdw.Services.Abstractions;
using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Results;
using Fdw.Services;
using Fdw.Services.DataVault.Abstractions;
using Fdw.Services.DataVault.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.DataVault;

/// <summary>
/// Default implementation of <see cref="IDataVaultProvider"/>, adding the typed
/// <see cref="Get(DataVaultRequest, CancellationToken)"/> entry point over
/// <see cref="DomainServiceProviderBase{TService,TConfiguration,TFactory,TConfigurationProvider}"/>.
/// </summary>
/// <remarks>
/// Holds no implementation dependencies — it loads configuration and dispatches by
/// Implementation exactly like every other domain provider (see <c>ConnectionProvider</c>).
/// <see cref="Get(DataVaultRequest, CancellationToken)"/> only adds the empty-request validation the
/// base <c>Get(string)</c>/<c>Get(Guid)</c> overloads don't have, then delegates to them. The base dispatches to the vault's
/// implementation provider, which resolves the vault's connection and pepper and hands them to its factory (FDW-8471).
/// </remarks>
public sealed class DataVaultProvider
    : DomainServiceProviderBase<
          IDataVault,
          IDataVaultImplementationConfiguration,
          IDataVaultFactory<IDataVault, IDataVaultImplementationConfiguration>,
          IDataVaultConfigurationProvider>,
      IDataVaultProvider
{
    /// <summary>Gets how this provider reads the configuration it builds a service from.</summary>
    /// <remarks>This domain has no description fill today, so its configuration is read whole (FDW-7354).</remarks>
    protected override ConfigurationReadOptions ReadOptions => ConfigurationReadOptions.Whole;

    private readonly ILogger<DataVaultProvider> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DataVaultProvider"/> class.
    /// </summary>
    /// <param name="logger">Logger instance.</param>
    public DataVaultProvider(ILogger<DataVaultProvider> logger)
        : base(logger ?? NullLogger<DataVaultProvider>.Instance)
    {
        _logger = logger ?? NullLogger<DataVaultProvider>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDataVault>> Get(DataVaultRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null || (request.Id is null && string.IsNullOrWhiteSpace(request.Name)))
            return Failure.From(DataVaultLog<DataVaultProvider>.EmptyVaultRequest(_logger));

        return request.Id.HasValue
            ? await Get(request.Id.Value, cancellationToken).ConfigureAwait(false)
            : await Get(request.Name!, cancellationToken).ConfigureAwait(false);
    }
}

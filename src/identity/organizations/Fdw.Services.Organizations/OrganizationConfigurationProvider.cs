using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Services.Organizations.Configuration;
using Fdw.Services.Organizations.Logging;

namespace Fdw.Services.Organizations;

/// <summary>Supplies the configured organizations, read from <c>tenant.Organization</c> through the configuration gateway.</summary>
public sealed class OrganizationConfigurationProvider
    : DomainConfigurationProviderBase<IOrganizationImplementationConfiguration, OrganizationDomainConfiguration>,
      IOrganizationConfigurationProvider,
      IDomainRecordProvider<OrganizationDomainConfiguration>
{
    private readonly ILogger<OrganizationConfigurationProvider> _logger;

    /// <summary>Initializes the provider.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto <paramref name="dataStoreName"/>.</param>
    /// <param name="dataStoreName">The configuration connection the rows live on.</param>
    /// <param name="pathName">The schema the rows live in.</param>
    /// <param name="containerName">The domain table.</param>
    public OrganizationConfigurationProvider(
        ILogger<OrganizationConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _logger = logger;
    }

    /// <summary>Initializes the provider over a place the store states, read the first time a row is asked for (FDW-9172, h925): resolving the provider reads nothing.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the place's connection.</param>
    /// <param name="place">Reads the place the rows live in; it throws when the store does not state it, and that is not kept.</param>
    /// <param name="containerName">The domain table.</param>
    public OrganizationConfigurationProvider(
        ILogger<OrganizationConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        Func<ConfigurationPlace> place,
        string containerName)
        : base(logger, gatewayProvider, place, containerName)
    {
        _logger = logger;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IOrganizationImplementationConfiguration>> GetDefault(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var page = await Get(new DomainQuery(DefaultOf(tenantId), null, 0, 1, false, null), cancellationToken).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue) || pageValue is not { } read)
            return page.PassUp<IOrganizationImplementationConfiguration>();

        var found = await read.Items.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (!read.Outcome.IsSuccess)
            return read.Outcome.PassUp<IOrganizationImplementationConfiguration>();

        if (found is null)
            return NoDefault(tenantId);

        return (await Get(found.Id, cancellationToken).ConfigureAwait(false)).WhenAbsent(() => NoDefault(tenantId));
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IOrganizationImplementationConfiguration>> Change(
        Guid id, Func<IOrganizationImplementationConfiguration, Result> change, CancellationToken cancellationToken = default)
        => ChangeStored(id, change, cancellationToken);

    [ReturnsResultCodes(30002)]
    private Result<IOrganizationImplementationConfiguration> NoDefault(Guid tenantId)
        => Failure.From(OrganizationLookupLog<OrganizationConfigurationProvider>.NoDefaultOrganization(_logger, tenantId));

    // A tenant has one default organization at most: the store's unique index holds that.
    private static FilterExpression DefaultOf(Guid tenantId) => new()
    {
        Root = new FilterGroup
        {
            Operator = LogicalOperator.And,
            Nodes =
            [
                new FilterCondition { PropertyName = nameof(OrganizationDomainConfiguration.TenantId), Operator = FilterOperators.ByName("Equal"), Value = tenantId },
                new FilterCondition { PropertyName = nameof(OrganizationDomainConfiguration.IsDefault), Operator = FilterOperators.ByName("Equal"), Value = true },
            ],
        },
    };
}

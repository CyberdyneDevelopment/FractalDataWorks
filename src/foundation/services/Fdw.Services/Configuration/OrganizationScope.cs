using System;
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

/// <summary>The members that belong to one organization (FDW-10410). A member that belongs to the tenant as a whole is not in it.</summary>
public sealed class OrganizationScope : ConfigurationScopeBase
{
    private readonly Guid _organizationId;
    private readonly ILogger<OrganizationScope> _logger;

    /// <summary>Initializes a new instance of the <see cref="OrganizationScope"/> class.</summary>
    /// <param name="organizationId">The organization, which the caller has read.</param>
    /// <param name="platformMembers">Whether reads also answer platform-wide members.</param>
    /// <param name="logger">The logger.</param>
    public OrganizationScope(Guid organizationId, PlatformMembers platformMembers, ILogger<OrganizationScope>? logger)
        : base($"organization '{organizationId:D}'", platformMembers)
    {
        _organizationId = organizationId;
        _logger = logger ?? NullLogger<OrganizationScope>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21730)]
    public override Task<Result<IFilterNode>> Members<TImplementationConfiguration>(
        IDomainConfigurationProvider<TImplementationConfiguration> domain, CancellationToken cancellationToken = default)
        => Task.FromResult<Result<IFilterNode>>(domain is IOrganizationOwnedConfigurationProvider<TImplementationConfiguration>
            ? Result<IFilterNode>.Succeeded(MemberScope.OfOrganization(_organizationId))
            : Failure.From(ConfigurationScopeLog<OrganizationScope>.DomainNotScoped(_logger, typeof(TImplementationConfiguration).Name, Name)));

    /// <inheritdoc />
    [ReturnsResultCodes(21731)]
    public override Result Own<TImplementationConfiguration>(
        IDomainConfigurationProvider<TImplementationConfiguration> domain, TImplementationConfiguration record)
        => domain is IOrganizationOwnedConfigurationProvider<TImplementationConfiguration> owned && owned.GiveTo(record, _organizationId)
            ? Result.Succeeded()
            : Failure.From(ConfigurationScopeLog<OrganizationScope>.OwnedElsewhere(_logger, typeof(TImplementationConfiguration).Name, record.Name, Name));
}

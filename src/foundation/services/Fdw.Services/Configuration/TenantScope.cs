using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Configuration;

/// <summary>The members one tenant owns (FDW-10410).</summary>
/// <remarks>The store gives a new member the tenant the caller acts in, so a caller who acts in another tenant can make none in this scope.</remarks>
public sealed class TenantScope : ConfigurationScopeBase
{
    private readonly Guid _tenantId;

    /// <summary>Initializes a new instance of the <see cref="TenantScope"/> class.</summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="platformMembers">Whether reads also answer platform-wide members.</param>
    public TenantScope(Guid tenantId, PlatformMembers platformMembers)
        : base($"tenant '{tenantId:D}'", platformMembers)
    {
        _tenantId = tenantId;
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    public override Task<Result<IFilterNode>> Members<TImplementationConfiguration>(
        IDomainConfigurationProvider<TImplementationConfiguration> domain, CancellationToken cancellationToken = default)
        => Task.FromResult<Result<IFilterNode>>(Result<IFilterNode>.Succeeded(MemberScope.OfTenant(_tenantId)));
}
